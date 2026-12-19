(function () {
  "use strict";

  var api = typeof browser !== "undefined" ? browser : chrome;
  var HOST_NAME = "whatsapp_tray_host";
  var WHATSAPP_URL = "https://web.whatsapp.com/";

  var nativePort = null;
  var isConnected = false;
  var reconnectTimer = null;

  var activeWhatsAppTabId = null;
  var isDeduplicating = false;

  var settings = {
    soundEnabled: true,
    customToast: true,
    autoMinimizeToTray: true
  };

  function isWhatsAppUrl(url) {
    return typeof url === "string" && url.indexOf("https://web.whatsapp.com") === 0;
  }

  function loadSettings(callback) {
    api.storage.local.get(settings, function (stored) {
      if (!api.runtime.lastError && stored) {
        settings.soundEnabled = Boolean(stored.soundEnabled);
        settings.customToast = Boolean(stored.customToast);
        settings.autoMinimizeToTray = Boolean(stored.autoMinimizeToTray);
      }
      if (callback) callback();
    });
  }

  function saveSettings(partial, callback) {
    if (typeof partial.soundEnabled === "boolean") settings.soundEnabled = partial.soundEnabled;
    if (typeof partial.customToast === "boolean") settings.customToast = partial.customToast;
    if (typeof partial.autoMinimizeToTray === "boolean") settings.autoMinimizeToTray = partial.autoMinimizeToTray;

    api.storage.local.set(settings, function () {
      pushConfigToHost();
      broadcastConfigToTabs();
      if (callback) callback();
    });
  }

  function updateBadge() {
    if (isConnected) {
      api.browserAction.setBadgeText({ text: "ON" });
      api.browserAction.setBadgeBackgroundColor({ color: "#25D366" });
    } else {
      api.browserAction.setBadgeText({ text: "!" });
      api.browserAction.setBadgeBackgroundColor({ color: "#D97706" });
    }
  }

  // Ensures only ONE web.whatsapp.com tab ever exists in r3dfox so "Use here" conflicts never happen
  function dedupeWhatsAppTabs(preferTabId, focusKeeperIfDupeWasActive, callback) {
    if (isDeduplicating) {
      querySingleWhatsAppTab(callback);
      return;
    }

    api.tabs.query({ url: "https://web.whatsapp.com/*" }, function (tabs) {
      if (api.runtime.lastError || !tabs || tabs.length === 0) {
        activeWhatsAppTabId = null;
        if (callback) callback(null);
        return;
      }

      if (tabs.length === 1) {
        activeWhatsAppTabId = tabs[0].id;
        if (callback) callback(tabs[0]);
        return;
      }

      isDeduplicating = true;
      var keeper = null;

      if (activeWhatsAppTabId !== null) {
        for (var a = 0; a < tabs.length; a++) {
          if (tabs[a].id === activeWhatsAppTabId) { keeper = tabs[a]; break; }
        }
      }
      if (!keeper && preferTabId !== null && preferTabId !== undefined) {
        for (var b = 0; b < tabs.length; b++) {
          if (tabs[b].id === preferTabId) { keeper = tabs[b]; break; }
        }
      }
      if (!keeper) {
        for (var c = 0; c < tabs.length; c++) {
          if (tabs[c].pinned) { keeper = tabs[c]; break; }
        }
      }
      if (!keeper) keeper = tabs[0];

      activeWhatsAppTabId = keeper.id;

      var toClose = [];
      var closedActiveTab = false;
      for (var i = 0; i < tabs.length; i++) {
        if (tabs[i].id !== keeper.id) {
          if (tabs[i].active) closedActiveTab = true;
          toClose.push(tabs[i].id);
        }
      }

      var finish = function () {
        isDeduplicating = false;
        setTimeout(function () {
          api.tabs.sendMessage(keeper.id, { type: "AUTO_USE_HERE" }, function () {
            void api.runtime.lastError;
          });
        }, 350);

        if (closedActiveTab && focusKeeperIfDupeWasActive) {
          api.tabs.update(keeper.id, { active: true }, function () {
            void api.runtime.lastError;
            if (keeper.windowId !== undefined) {
              api.windows.update(keeper.windowId, { focused: true }, function () {
                void api.runtime.lastError;
              });
            }
          });
        }
        if (callback) callback(keeper);
      };

      if (toClose.length > 0) {
        api.tabs.remove(toClose, function () {
          void api.runtime.lastError;
          finish();
        });
      } else {
        finish();
      }
    });
  }

  function querySingleWhatsAppTab(callback) {
    api.tabs.query({ url: "https://web.whatsapp.com/*" }, function (tabs) {
      if (api.runtime.lastError || !tabs || tabs.length === 0) {
        if (callback) callback(null);
        return;
      }
      if (tabs.length === 1) {
        activeWhatsAppTabId = tabs[0].id;
        if (callback) callback(tabs[0]);
        return;
      }
      for (var i = 0; i < tabs.length; i++) {
        if (tabs[i].id === activeWhatsAppTabId) {
          if (callback) callback(tabs[i]);
          return;
        }
      }
      if (callback) callback(tabs[0]);
    });
  }

  function sendToWhatsAppTab(payload, callback) {
    dedupeWhatsAppTabs(null, false, function (tab) {
      if (!tab) {
        sendToHost({
          cmd: "state_update",
          whatsappOpen: false,
          loggedIn: false,
          sessionConflict: false,
          serverState: "offline",
          serverLabel: "WhatsApp Tab Closed",
          activeChat: "",
          activeChatStatus: "",
          activeChatOnline: false,
          activeChatTyping: false,
          chats: [],
          messages: [],
          emojiIcons: {}
        });
        if (callback) callback(false);
        return;
      }

      api.tabs.sendMessage(tab.id, payload, function () {
        var hadErr = Boolean(api.runtime.lastError);
        if (callback) callback(!hadErr);
      });
    });
  }

  function broadcastConfigToTabs() {
    api.tabs.query({ url: "https://web.whatsapp.com/*" }, function (tabs) {
      if (api.runtime.lastError || !tabs) return;
      for (var i = 0; i < tabs.length; i++) {
        api.tabs.sendMessage(tabs[i].id, {
          type: "CONFIG_UPDATED",
          useCustomToast: Boolean(isConnected && settings.customToast)
        }, function () {
          void api.runtime.lastError;
        });
      }
    });
  }

  function sendToHost(payload) {
    if (!nativePort || !isConnected) {
      connectNativeHost();
    }
    if (!nativePort) return false;
    try {
      nativePort.postMessage(payload);
      return true;
    } catch (e) {
      isConnected = false;
      updateBadge();
      scheduleReconnect();
      return false;
    }
  }

  function pushConfigToHost() {
    if (!isConnected) return;
    sendToHost({
      cmd: "config",
      sound: settings.soundEnabled,
      autoMinimize: settings.autoMinimizeToTray
    });
  }

  function focusOrOpenWhatsApp(pinTab, focusWindow, callback) {
    dedupeWhatsAppTabs(null, false, function (tab) {
      if (tab) {
        api.tabs.update(tab.id, { active: true, pinned: pinTab ? true : tab.pinned }, function () {
          void api.runtime.lastError;
          if (focusWindow && tab.windowId !== undefined) {
            api.windows.update(tab.windowId, { focused: true }, function () {
              void api.runtime.lastError;
              if (callback) callback(tab);
            });
          } else if (callback) {
            callback(tab);
          }
        });
      } else {
        api.tabs.create({ url: WHATSAPP_URL, active: true, pinned: Boolean(pinTab) }, function (newTab) {
          if (newTab) activeWhatsAppTabId = newTab.id;
          if (callback) callback(newTab);
        });
      }
    });
  }

  function scheduleReconnect() {
    if (reconnectTimer) return;
    reconnectTimer = setTimeout(function () {
      reconnectTimer = null;
      connectNativeHost();
    }, 5000);
  }

  function connectNativeHost() {
    if (nativePort) return;
    try {
      nativePort = api.runtime.connectNative(HOST_NAME);
      isConnected = true;
      updateBadge();

      nativePort.onMessage.addListener(function (msg) {
        if (!msg || !msg.cmd) return;

        if (msg.cmd === "focus_whatsapp") {
          focusOrOpenWhatsApp(true, true);
        } else if (msg.cmd === "ensure_whatsapp_tab") {
          focusOrOpenWhatsApp(true, false, function () {
            setTimeout(function () {
              sendToWhatsAppTab({ type: "REQUEST_SYNC" });
            }, 2200);
          });
        } else if (msg.cmd === "use_here") {
          sendToWhatsAppTab({ type: "AUTO_USE_HERE" });
        } else if (msg.cmd === "request_sync") {
          sendToWhatsAppTab({ type: "REQUEST_SYNC" });
        } else if (msg.cmd === "select_chat") {
          sendToWhatsAppTab({ type: "SELECT_CHAT", title: msg.title || "" });
        } else if (msg.cmd === "send_message") {
          sendToWhatsAppTab({
            type: "SEND_MESSAGE",
            text: msg.text || "",
            chatTitle: msg.chatTitle || ""
          });
        } else if (msg.cmd === "request_media") {
          sendToWhatsAppTab({
            type: "REQUEST_MEDIA",
            requestId: msg.requestId || "",
            mediaId: msg.mediaId || "",
            mediaType: msg.mediaType || "photo"
          });
        }
      });

      nativePort.onDisconnect.addListener(function () {
        void api.runtime.lastError;
        nativePort = null;
        isConnected = false;
        updateBadge();
        broadcastConfigToTabs();
        scheduleReconnect();
      });

      pushConfigToHost();
      broadcastConfigToTabs();
      setTimeout(function () {
        sendToWhatsAppTab({ type: "REQUEST_SYNC" });
      }, 900);
    } catch (e) {
      nativePort = null;
      isConnected = false;
      updateBadge();
      scheduleReconnect();
    }
  }

  // Auto-deduplicate whenever a second WhatsApp tab opens, and auto-sync when loaded
  api.tabs.onUpdated.addListener(function (tabId, changeInfo, tab) {
    var url = changeInfo.url || (tab && tab.url) || "";
    if (!isWhatsAppUrl(url)) return;

    if (changeInfo.url || changeInfo.status === "loading") {
      dedupeWhatsAppTabs(activeWhatsAppTabId, true);
    }

    if (changeInfo.status === "complete") {
      dedupeWhatsAppTabs(activeWhatsAppTabId, true, function (keeper) {
        if (keeper && keeper.id === tabId) {
          setTimeout(function () {
            api.tabs.sendMessage(tabId, { type: "REQUEST_SYNC" }, function () {
              void api.runtime.lastError;
            });
          }, 1200);
        }
      });
    }
  });

  api.tabs.onRemoved.addListener(function (tabId) {
    if (tabId === activeWhatsAppTabId) {
      activeWhatsAppTabId = null;
      querySingleWhatsAppTab(function (remaining) {
        if (!remaining) {
          sendToHost({
            cmd: "state_update",
            whatsappOpen: false,
            loggedIn: false,
            sessionConflict: false,
            serverState: "offline",
            serverLabel: "WhatsApp Tab Closed",
            activeChat: "",
            activeChatStatus: "",
            activeChatOnline: false,
            activeChatTyping: false,
            chats: [],
            messages: [],
            emojiIcons: {}
          });
        }
      });
    }
  });

  api.runtime.onMessage.addListener(function (msg, sender, sendResponse) {
    if (!msg || !msg.type) return;

    var senderTabId = (sender && sender.tab && sender.tab.id !== undefined) ? sender.tab.id : null;

    if (msg.type === "GET_STATUS") {
      querySingleWhatsAppTab(function (tab) {
        sendResponse({
          connected: isConnected,
          whatsappOpen: Boolean(tab),
          settings: settings
        });
      });
      return true;
    }

    if (msg.type === "WA_NOTIFICATION") {
      if (senderTabId !== null) activeWhatsAppTabId = senderTabId;
      if (isConnected && settings.customToast) {
        sendToHost({
          cmd: "toast",
          title: msg.title || "WhatsApp",
          body: msg.body || "New message",
          sound: settings.soundEnabled
        });
      }
      sendResponse({ ok: true });
      return;
    }

    if (msg.type === "WA_STATE_SNAPSHOT") {
      if (msg.loggedIn && senderTabId !== null) {
        activeWhatsAppTabId = senderTabId;
      } else if (activeWhatsAppTabId !== null && senderTabId !== null && senderTabId !== activeWhatsAppTabId) {
        sendResponse({ ok: true });
        return;
      }

      if (isConnected) {
        sendToHost({
          cmd: "state_update",
          whatsappOpen: true,
          loggedIn: Boolean(msg.loggedIn),
          sessionConflict: Boolean(msg.sessionConflict),
          serverState: msg.serverState || "online",
          serverLabel: msg.serverLabel || "Server: Online",
          activeChat: msg.activeChat || "",
          activeChatStatus: msg.activeChatStatus || "",
          activeChatOnline: Boolean(msg.activeChatOnline),
          activeChatTyping: Boolean(msg.activeChatTyping),
          chats: msg.chats || [],
          messages: msg.messages || [],
          emojiIcons: msg.emojiIcons || {}
        });
      }
      sendResponse({ ok: true });
      return;
    }

    if (msg.type === "WA_SEND_RESULT") {
      if (isConnected) {
        sendToHost({
          cmd: "send_result",
          ok: Boolean(msg.ok),
          error: msg.error || ""
        });
      }
      sendResponse({ ok: true });
      return;
    }

    if (msg.type === "WA_MEDIA_STATUS") {
      if (isConnected) {
        sendToHost({
          cmd: "media_status",
          requestId: msg.requestId || "",
          status: msg.status || ""
        });
      }
      sendResponse({ ok: true });
      return;
    }

    if (msg.type === "WA_MEDIA_CHUNK") {
      if (isConnected) {
        sendToHost({
          cmd: "media_chunk",
          requestId: msg.requestId || "",
          mediaType: msg.mediaType || "photo",
          mime: msg.mime || "image/jpeg",
          index: msg.index || 0,
          total: msg.total || 1,
          data: msg.data || ""
        });
      }
      sendResponse({ ok: true });
      return;
    }

    if (msg.type === "WA_MEDIA_ERROR") {
      if (isConnected) {
        sendToHost({
          cmd: "media_error",
          requestId: msg.requestId || "",
          error: msg.error || "Could not load media."
        });
      }
      sendResponse({ ok: true });
      return;
    }

    if (msg.type === "OPEN_MINI_MESSENGER") {
      var sentOpen = sendToHost({ cmd: "open_messenger" });
      sendToWhatsAppTab({ type: "REQUEST_SYNC" });
      sendResponse({ ok: sentOpen });
      return;
    }

    if (msg.type === "HIDE_TO_TRAY") {
      focusOrOpenWhatsApp(true, false, function () {
        setTimeout(function () {
          var sent = sendToHost({ cmd: "hide" });
          sendResponse({ ok: sent });
        }, 150);
      });
      return true;
    }

    if (msg.type === "OPEN_WHATSAPP") {
      focusOrOpenWhatsApp(true, true, function () {
        sendResponse({ ok: true });
      });
      return true;
    }

    if (msg.type === "TEST_TOAST") {
      var sentTest = sendToHost({
        cmd: "toast",
        title: "WhatsApp Tray Test",
        body: "Click this popup to open your Mini Messenger right above the tray!",
        sound: settings.soundEnabled
      });
      sendResponse({ ok: sentTest });
      return;
    }

    if (msg.type === "UPDATE_SETTINGS") {
      saveSettings(msg.settings || {}, function () {
        sendResponse({ ok: true, settings: settings });
      });
      return true;
    }

    if (msg.type === "RECONNECT_HOST") {
      if (nativePort) {
        try { nativePort.disconnect(); } catch (e) {}
        nativePort = null;
      }
      isConnected = false;
      connectNativeHost();
      setTimeout(function () {
        sendResponse({ connected: isConnected });
      }, 300);
      return true;
    }
  });

  loadSettings(function () {
    connectNativeHost();
  });
})();