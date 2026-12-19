(function () {
  "use strict";

  var api = typeof browser !== "undefined" ? browser : chrome;

  // Inject page-hook.js into WhatsApp Web page context at document_start
  try {
    var script = document.createElement("script");
    script.src = api.runtime.getURL("page-hook.js");
    script.async = false;
    (document.head || document.documentElement).appendChild(script);
    script.onload = function () {
      script.remove();
      syncConfigToPage();
      setTimeout(function () {
        postToPage({ type: "REQUEST_SYNC" });
      }, 2000);
    };
  } catch (e) {}

  var lastNotifTimestamp = 0;
  var lastUnreadCount = 0;

  function postToPage(payload) {
    payload.source = "WA_TRAY_CMD";
    window.postMessage(payload, "https://web.whatsapp.com");
  }

  function syncConfigToPage() {
    api.runtime.sendMessage({ type: "GET_STATUS" }, function (resp) {
      if (api.runtime.lastError || !resp) return;
      postToPage({
        type: "CONFIG",
        useCustomToast: Boolean(resp.connected && resp.settings && resp.settings.customToast)
      });
    });
  }

  // Relay events from page-hook.js -> background.js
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
    } else if (data.type === "STATE_SNAPSHOT") {
      api.runtime.sendMessage({
        type: "WA_STATE_SNAPSHOT",
        loggedIn: Boolean(data.loggedIn),
        activeChat: data.activeChat || "",
        chats: Array.isArray(data.chats) ? data.chats : [],
        messages: Array.isArray(data.messages) ? data.messages : []
      });
    } else if (data.type === "SEND_RESULT") {
      api.runtime.sendMessage({
        type: "WA_SEND_RESULT",
        ok: Boolean(data.ok),
        error: data.error || ""
      });
    }
  });

  // Receive commands from background.js -> relay to page-hook.js
  api.runtime.onMessage.addListener(function (msg, sender, sendResponse) {
    if (!msg || !msg.type) return;

    if (msg.type === "CONFIG_UPDATED") {
      postToPage({
        type: "CONFIG",
        useCustomToast: Boolean(msg.useCustomToast)
      });
    } else if (msg.type === "REQUEST_SYNC") {
      postToPage({ type: "REQUEST_SYNC" });
    } else if (msg.type === "SELECT_CHAT") {
      postToPage({ type: "SELECT_CHAT", title: msg.title || "" });
    } else if (msg.type === "SEND_MESSAGE") {
      postToPage({
        type: "SEND_MESSAGE",
        text: msg.text || "",
        chatTitle: msg.chatTitle || ""
      });
    }

    if (sendResponse) sendResponse({ ok: true });
  });

  // Title fallback watcher in case browser Notification permission isn't enabled yet
  function checkTitleUnread() {
    var m = /^\((\d+)\)\s*WhatsApp/i.exec(document.title || "");
    var count = m ? parseInt(m[1], 10) : 0;

    if (count > lastUnreadCount) {
      var now = Date.now();
      if (now - lastNotifTimestamp > 4000) {
        api.runtime.sendMessage({
          type: "WA_NOTIFICATION",
          title: "WhatsApp",
          body: count === 1
            ? "You have 1 unread message. Click to read & reply."
            : "You have " + count + " unread messages. Click to read & reply."
        });
      }
      postToPage({ type: "REQUEST_SYNC" });
    }
    lastUnreadCount = count;
  }

  setInterval(checkTitleUnread, 2500);
  setTimeout(syncConfigToPage, 1500);
})();
