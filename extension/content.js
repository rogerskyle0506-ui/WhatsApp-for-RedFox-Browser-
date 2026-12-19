(function () {
  "use strict";

  var api = typeof browser !== "undefined" ? browser : chrome;

  // Inject page-hook.js into WhatsApp Web's page context at document_start
  try {
    var script = document.createElement("script");
    script.src = api.runtime.getURL("page-hook.js");
    script.async = false;
    (document.head || document.documentElement).appendChild(script);
    script.onload = function () {
      script.remove();
      syncConfigToPage();
    };
  } catch (e) {
    // Ignore injection errors
  }

  var lastNotifTimestamp = 0;
  var lastUnreadCount = 0;

  function syncConfigToPage() {
    api.runtime.sendMessage({ type: "GET_STATUS" }, function (resp) {
      if (api.runtime.lastError || !resp) return;
      window.postMessage(
        {
          source: "WA_TRAY_CONFIG",
          useCustomToast: Boolean(resp.connected && resp.settings && resp.settings.customToast)
        },
        "https://web.whatsapp.com"
      );
    });
  }

  // Listen for notifications captured by page-hook.js
  window.addEventListener("message", function (event) {
    if (event.source !== window) return;
    var data = event.data;
    if (!data || data.source !== "WA_TRAY_BRIDGE") return;

    if (data.type === "NOTIFICATION") {
      lastNotifTimestamp = Date.now();
      api.runtime.sendMessage({
        type: "WA_NOTIFICATION",
        title: data.title || "WhatsApp",
        body: data.body || "New message"
      });
    }
  });

  // Listen for live setting updates from background.js
  api.runtime.onMessage.addListener(function (msg) {
    if (msg && msg.type === "CONFIG_UPDATED") {
      window.postMessage(
        {
          source: "WA_TRAY_CONFIG",
          useCustomToast: Boolean(msg.useCustomToast)
        },
        "https://web.whatsapp.com"
      );
    }
  });

  // Fallback watcher: if WhatsApp Web notifications aren't allowed yet,
  // still watch the tab title "(1) WhatsApp" so you never miss incoming texts.
  function checkTitleUnread() {
    var m = /^\((\d+)\)\s*WhatsApp/i.exec(document.title || "");
    var count = m ? parseInt(m[1], 10) : 0;

    if (count > lastUnreadCount) {
      var now = Date.now();
      // Only fire fallback if real Notification hook didn't already fire recently
      if (now - lastNotifTimestamp > 4000) {
        api.runtime.sendMessage({
          type: "WA_NOTIFICATION",
          title: "WhatsApp",
          body: count === 1
            ? "You have 1 unread message. Click to open WhatsApp."
            : "You have " + count + " unread messages. Click to open WhatsApp."
        });
      }
    }
    lastUnreadCount = count;
  }

  setInterval(checkTitleUnread, 2500);
  setTimeout(syncConfigToPage, 1500);
})();
