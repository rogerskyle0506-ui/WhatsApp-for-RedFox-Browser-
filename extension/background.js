(function () {
  "use strict";

  var api = typeof browser !== "undefined" ? browser : chrome;
  var HOST_NAME = "whatsapp_tray_host";
  var WHATSAPP_URL = "https://web.whatsapp.com/";

  var nativePort = null;
  var isConnected = false;
  var reconnectTimer = null;

  var settings = {
    soundEnabled: true,
    customToast: true,
    autoMinimizeToTray: true
  };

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

  function queryWhatsAppTab(callback) {
    api.tabs.query({ url: "https://web.whatsapp.com/*" }, function (tabs) {
      if (api.runtime.lastError || !tabs || tabs.length === 0) {
        callback(null);
      } else {
        callback(tabs[0]);
      }
    });
  }

  function sendToWhatsAppTab(payload, callback) {
    queryWhatsAppTab(function (tab) {
      if (!tab) {
        sendToHost({
          cmd: "state_update",
          whatsappOpen: false,
          loggedIn: false,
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
    queryWhatsAppTab(function (tab) {
      if (tab) {
        api.tabs.update(tab.id, { active: true, pinned: pinTab ? true : tab.pinned }, function () {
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
            }, 2500);
          });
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
      }, 1000);
    } catch (e) {
      nativePort = null;
      isConnected = false;
      updateBadge();
      scheduleReconnect();
    }
  }

  api.runtime.onMessage.addListener(function (msg, sender, sendResponse) {
    if (!msg || !msg.type) return;

    if (msg.type === "GET_STATUS") {
      queryWhatsAppTab(function (tab) {
        sendResponse({
          connected: isConnected,
          whatsappOpen: Boolean(tab),
          settings: settings
        });
      });
      return true;
    }

    if (msg.type === "WA_NOTIFICATION") {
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
      if (isConnected) {
        sendToHost({
          cmd: "state_update",
          whatsappOpen: true,
          loggedIn: Boolean(msg.loggedIn),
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