(function () {
  "use strict";

  if (window.__WA_TRAY_CONTENT_HOOKED__) return;
  window.__WA_TRAY_CONTENT_HOOKED__ = true;

  var api = typeof browser !== "undefined" ? browser : chrome;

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
      }, 1500);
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
        sessionConflict: Boolean(data.sessionConflict),
        serverState: data.serverState || "online",
        serverLabel: data.serverLabel || "Server: Online",
        activeChat: data.activeChat || "",
        activeChatStatus: data.activeChatStatus || "",
        activeChatOnline: Boolean(data.activeChatOnline),
        activeChatTyping: Boolean(data.activeChatTyping),
        chats: Array.isArray(data.chats) ? data.chats : [],
        messages: Array.isArray(data.messages) ? data.messages : [],
        emojiIcons: data.emojiIcons || {}
      });
    } else if (data.type === "SEND_RESULT") {
      api.runtime.sendMessage({
        type: "WA_SEND_RESULT",
        ok: Boolean(data.ok),
        error: data.error || ""
      });
    } else if (data.type === "MEDIA_STATUS") {
      api.runtime.sendMessage({
        type: "WA_MEDIA_STATUS",
        requestId: data.requestId || "",
        status: data.status || ""
      });
    } else if (data.type === "MEDIA_CHUNK") {
      api.runtime.sendMessage({
        type: "WA_MEDIA_CHUNK",
        requestId: data.requestId || "",
        mediaType: data.mediaType || "photo",
        mime: data.mime || "image/jpeg",
        index: data.index || 0,
        total: data.total || 1,
        data: data.data || ""
      });
    } else if (data.type === "MEDIA_ERROR") {
      api.runtime.sendMessage({
        type: "WA_MEDIA_ERROR",
        requestId: data.requestId || "",
        error: data.error || "Failed to load media."
      });
    }
  });

  api.runtime.onMessage.addListener(function (msg, sender, sendResponse) {
    if (!msg || !msg.type) return;

    if (msg.type === "CONFIG_UPDATED") {
      postToPage({
        type: "CONFIG",
        useCustomToast: Boolean(msg.useCustomToast)
      });
    } else if (msg.type === "REQUEST_SYNC") {
      postToPage({ type: "REQUEST_SYNC" });
    } else if (msg.type === "AUTO_USE_HERE") {
      postToPage({ type: "AUTO_USE_HERE" });
    } else if (msg.type === "SELECT_CHAT") {
      postToPage({ type: "SELECT_CHAT", title: msg.title || "" });
    } else if (msg.type === "SEND_MESSAGE") {
      postToPage({
        type: "SEND_MESSAGE",
        text: msg.text || "",
        chatTitle: msg.chatTitle || ""
      });
    } else if (msg.type === "REQUEST_MEDIA") {
      postToPage({
        type: "REQUEST_MEDIA",
        requestId: msg.requestId || "",
        mediaId: msg.mediaId || "",
        mediaType: msg.mediaType || "photo"
      });
    }

    if (sendResponse) sendResponse({ ok: true });
  });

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
  setTimeout(syncConfigToPage, 1200);
})();