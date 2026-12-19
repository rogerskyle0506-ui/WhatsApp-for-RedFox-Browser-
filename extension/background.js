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

  function broadcastConfigToTabs() {
    api.tabs.query({ url: "https://web.whatsapp.com/*" }, function (tabs) {
      if (api.runtime.lastError || !tabs) return;
      for (var i = 0; i < tabs.length; i++) {
        api.tabs.sendMessage(tabs[i].id, {
          type: "CONFIG_UPDATED",
          useCustomToast: Boolean(isConnected && settings.customToast)
        }, function () {
          // Ignore tabs that haven't finished loading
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

  function focusOrOpenWhatsApp(pinTab, callback) {
    api.tabs.query({ url: "https://web.whatsapp.com/*" }, function (tabs) {
      if (!api.runtime.lastError && tabs && tabs.length > 0) {
        var tab = tabs[0];
        api.tabs.update(tab.id, { active: true, pinned: pinTab ? true : tab.pinned }, function () {
          if (tab.windowId !== undefined) {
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
          focusOrOpenWhatsApp(false);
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
    } catch (e) {
      nativePort = null;
      isConnected = false;
      updateBadge();
      scheduleReconnect();
    }
  }

  // Handle messages from content.js and popup.js
  api.runtime.onMessage.addListener(function (msg, sender, sendResponse) {
    if (!msg || !msg.type) return;

    if (msg.type === "GET_STATUS") {
      api.tabs.query({ url: "https://web.whatsapp.com/*" }, function (tabs) {
        sendResponse({
          connected: isConnected,
          whatsappOpen: Boolean(tabs && tabs.length > 0),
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

    if (msg.type === "HIDE_TO_TRAY") {
      focusOrOpenWhatsApp(true, function () {
        setTimeout(function () {
          var sent = sendToHost({ cmd: "hide" });
          sendResponse({ ok: sent });
        }, 150);
      });
      return true;
    }

    if (msg.type === "OPEN_WHATSAPP") {
      focusOrOpenWhatsApp(true, function () {
        sendResponse({ ok: true });
      });
      return true;
    }

    if (msg.type === "TEST_TOAST") {
      var sent = sendToHost({
        cmd: "toast",
        title: "WhatsApp Tray Test",
        body: "Looking good! Incoming WhatsApp messages will pop up right here.",
        sound: settings.soundEnabled
      });
      sendResponse({ ok: sent });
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

  // Boot up
  loadSettings(function () {
    connectNativeHost();
  });
})();
