(function () {
  "use strict";

  if (window.__WA_TRAY_HOOKED__) return;
  window.__WA_TRAY_HOOKED__ = true;

  var cfg = {
    useCustomToast: true
  };

  var isSendingMessage = false;

  function postToContent(payload) {
    try {
      payload.source = "WA_TRAY_BRIDGE";
      window.postMessage(payload, "https://web.whatsapp.com");
    } catch (e) {
      // Ignore bridge errors
    }
  }

  // -------------------------------------------------------------------
  // 1. NOTIFICATION HOOK (Captures incoming WhatsApp Web notifications)
  // -------------------------------------------------------------------
  function relayNotification(title, options) {
    var opts = options || {};
    postToContent({
      type: "NOTIFICATION",
      title: String(title || "WhatsApp"),
      body: String(opts.body || ""),
      tag: String(opts.tag || "")
    });
    scheduleSync(600);
  }

  var OrigNotification = window.Notification;
  if (typeof OrigNotification === "function") {
    function WrappedNotification(title, options) {
      relayNotification(title, options);

      if (cfg.useCustomToast) {
        return {
          title: String(title || "WhatsApp"),
          body: String((options && options.body) || ""),
          tag: String((options && options.tag) || ""),
          onclick: null,
          onclose: null,
          onerror: null,
          onshow: null,
          close: function () {},
          addEventListener: function () {},
          removeEventListener: function () {},
          dispatchEvent: function () { return true; }
        };
      }
      return new OrigNotification(title, options);
    }

    Object.defineProperty(WrappedNotification, "permission", {
      get: function () { return OrigNotification.permission; },
      configurable: true
    });

    if ("maxActions" in OrigNotification) {
      Object.defineProperty(WrappedNotification, "maxActions", {
        get: function () { return OrigNotification.maxActions; },
        configurable: true
      });
    }

    WrappedNotification.requestPermission = function (cb) {
      return OrigNotification.requestPermission(cb);
    };
    WrappedNotification.prototype = OrigNotification.prototype;
    window.Notification = WrappedNotification;
  }

  if (
    typeof ServiceWorkerRegistration !== "undefined" &&
    ServiceWorkerRegistration.prototype &&
    typeof ServiceWorkerRegistration.prototype.showNotification === "function"
  ) {
    var origShow = ServiceWorkerRegistration.prototype.showNotification;
    ServiceWorkerRegistration.prototype.showNotification = function (title, options) {
      relayNotification(title, options);
      if (cfg.useCustomToast) {
        return Promise.resolve();
      }
      return origShow.apply(this, arguments);
    };
  }

  // -------------------------------------------------------------------
  // 2. WHATSAPP WEB DOM READER (Chats + Last 20 Messages)
  // -------------------------------------------------------------------
  function cleanText(str) {
    if (!str) return "";
    return String(str).replace(/\u200e|\u200f|\u202a|\u202c/g, "").replace(/\s+/g, " ").trim();
  }

  function isLoggedIn() {
    return Boolean(document.querySelector("#pane-side"));
  }

  function getRowTopOffset(el) {
    var cur = el;
    for (var i = 0; i < 4 && cur; i++) {
      if (cur.style && cur.style.transform) {
        var m = /translateY\(([-\d.]+)px\)/i.exec(cur.style.transform);
        if (m) return parseFloat(m[1]);
      }
      cur = cur.parentElement;
    }
    var rect = el.getBoundingClientRect ? el.getBoundingClientRect() : null;
    return rect ? rect.top : 0;
  }

  function getChatRows() {
    var pane = document.querySelector("#pane-side");
    if (!pane) return [];

    var nodes = pane.querySelectorAll('[role="listitem"], [role="row"]');
    var rows = [];
    for (var i = 0; i < nodes.length; i++) {
      var node = nodes[i];
      if (node.parentElement && node.parentElement.closest && node.parentElement.closest('[role="listitem"], [role="row"]')) {
        continue;
      }
      if (!node.querySelector('span[title]')) continue;
      rows.push({ el: node, top: getRowTopOffset(node) });
    }

    rows.sort(function (a, b) { return a.top - b.top; });
    return rows;
  }

  function extractChatTitleFromRow(rowEl) {
    var titleSpans = rowEl.querySelectorAll('span[dir="auto"][title], span[title]');
    for (var i = 0; i < titleSpans.length; i++) {
      var sp = titleSpans[i];
      var t = cleanText(sp.getAttribute("title"));
      if (!t) continue;
      if (/^(muted|pinned|unread|delivered|read|sent|typing)/i.test(t)) continue;
      return t;
    }
    return "";
  }

  function extractChats() {
    var rows = getChatRows();
    var chats = [];
    var seen = {};

    for (var i = 0; i < rows.length && chats.length < 18; i++) {
      var row = rows[i].el;
      var title = extractChatTitleFromRow(row);
      if (!title || seen[title]) continue;
      seen[title] = true;

      var preview = "";
      var spans = row.querySelectorAll("span[title]");
      for (var j = 0; j < spans.length; j++) {
        var val = cleanText(spans[j].getAttribute("title"));
        if (val && val !== title) {
          preview = val;
          break;
        }
      }
      if (!preview) {
        var previewEl = row.querySelector('span[dir="ltr"], span[dir="auto"]:not([title])');
        if (previewEl) {
          var txt = cleanText(previewEl.textContent);
          if (txt && txt !== title) preview = txt;
        }
      }

      var unread = 0;
      var unreadEl = row.querySelector('[aria-label*="unread" i], [data-testid="icon-unread-count"]');
      if (unreadEl) {
        var numTxt = cleanText(unreadEl.textContent);
        var parsed = parseInt(numTxt, 10);
        if (!isNaN(parsed) && parsed > 0) {
          unread = parsed;
        } else {
          var aria = unreadEl.getAttribute("aria-label") || "";
          var am = /(\d+)/.exec(aria);
          unread = am ? parseInt(am[1], 10) : 1;
        }
      }

      var selected = row.getAttribute("aria-selected") === "true" ||
        Boolean(row.querySelector('[aria-selected="true"]'));

      chats.push({
        title: title,
        preview: preview.substring(0, 90),
        unread: unread,
        selected: selected
      });
    }

    return chats;
  }

  function getActiveChatTitle() {
    var header = document.querySelector("#main header");
    if (!header) return "";

    var titled = header.querySelector('span[dir="auto"][title], span[title]');
    if (titled) {
      var t = cleanText(titled.getAttribute("title"));
      if (t) return t;
    }

    var spans = header.querySelectorAll('span[dir="auto"]');
    for (var i = 0; i < spans.length; i++) {
      var txt = cleanText(spans[i].textContent);
      if (txt && !/^(click here|online|typing|last seen|recording)/i.test(txt)) {
        return txt;
      }
    }
    return "";
  }

  function parsePrePlainText(pre) {
    var res = { time: "", sender: "" };
    if (!pre) return res;
    var m = /^\[([^\]]+)\]\s*(.*?):\s*$/.exec(pre.trim());
    if (m) {
      var dt = m[1].split(",");
      res.time = cleanText(dt[0] || m[1]);
      res.sender = cleanText(m[2] || "");
    }
    return res;
  }

  function detectFromMe(el) {
    if (!el) return false;

    // 1. Check message-out / message-in classes on self, child, or parent
    if (el.classList && el.classList.contains("message-out")) return true;
    if (el.querySelector && el.querySelector(".message-out")) return true;
    if (el.closest && el.closest(".message-out")) return true;

    // 2. Check WhatsApp data-id ("true_..." = sent by you, "false_..." = received)
    var idEl = (el.hasAttribute && el.hasAttribute("data-id"))
      ? el
      : ((el.closest && el.closest("[data-id]")) || (el.querySelector && el.querySelector("[data-id]")));
    if (idEl) {
      var did = (idEl.getAttribute("data-id") || "").toLowerCase();
      if (did.indexOf("true_") === 0) return true;
      if (did.indexOf("false_") === 0) return false;
    }

    // 3. Check outgoing-only icons (delivery/read checkmarks & right bubble tail)
    if (el.querySelector && el.querySelector(
      '[data-icon*="dblcheck"], [data-icon*="msg-check"], [data-icon*="msg-time"], [data-icon*="tail-out"], ' +
      '[data-testid*="msg-dblcheck"], [data-testid*="msg-check"], [data-testid*="msg-time"], ' +
      'span[aria-label="Read" i], span[aria-label="Delivered" i], span[aria-label="Sent" i], span[aria-label="Pending" i]'
    )) {
      return true;
    }

    // 4. Visual right-side alignment fallback
    try {
      var mainEl = document.querySelector("#main");
      var bubbleEl = el.querySelector("[data-pre-plain-text]") || el;
      if (mainEl && bubbleEl && mainEl.getBoundingClientRect && bubbleEl.getBoundingClientRect) {
        var mr = mainEl.getBoundingClientRect();
        var br = bubbleEl.getBoundingClientRect();
        if (mr.width > 100 && br.width > 0 && br.width < mr.width * 0.85) {
          var leftGap = br.left - mr.left;
          var rightGap = mr.right - br.right;
          if (leftGap > rightGap + 30) return true;
        }
      }
    } catch (e) {}

    return false;
  }

  function extractMessages(maxCount) {
    var limit = maxCount || 20;
    var main = document.querySelector("#main");
    if (!main) return [];

    var nodes = main.querySelectorAll("div.message-in, div.message-out");
    if (!nodes || nodes.length === 0) {
      var rawNodes = main.querySelectorAll("[data-id]");
      var filtered = [];
      for (var r = 0; r < rawNodes.length; r++) {
        var rn = rawNodes[r];
        if (rn.parentElement && rn.parentElement.closest) {
          var anc = rn.parentElement.closest("[data-id]");
          if (anc && main.contains(anc)) continue;
        }
        filtered.push(rn);
      }
      nodes = filtered;
    }

    var collected = [];
    var startIdx = Math.max(0, nodes.length - limit);

    for (var i = startIdx; i < nodes.length; i++) {
      var el = nodes[i];
      var fromMe = detectFromMe(el);

      var copyable = el.querySelector("[data-pre-plain-text]");
      var meta = parsePrePlainText(copyable ? copyable.getAttribute("data-pre-plain-text") : "");

      var textParts = [];
      var selectable = el.querySelectorAll("span.selectable-text");
      for (var j = 0; j < selectable.length; j++) {
        var sp = selectable[j];
        if (sp.closest && sp.closest('[aria-label*="Quoted" i], .quoted-mention')) {
          continue;
        }
        var part = sp.innerText || sp.textContent || "";
        part = part.replace(/\u200e|\u200f/g, "").trim();
        if (part) textParts.push(part);
      }

      var text = textParts.join("\n").trim();

      if (!text) {
        if (el.querySelector('[data-icon*="ptt"], [data-icon*="audio"], audio')) {
          text = "[Voice message]";
        } else if (el.querySelector('video, [data-icon*="video"]')) {
          text = "[Video]";
        } else if (el.querySelector('img[src^="blob:"], [data-icon*="image"]')) {
          text = "[Photo]";
        } else if (el.querySelector('[data-icon*="document"]')) {
          text = "[Document]";
        } else if (el.querySelector("img[alt]")) {
          var alt = cleanText(el.querySelector("img[alt]").getAttribute("alt"));
          text = alt ? alt : "[Sticker / Media]";
        } else {
          continue;
        }
      }

      var timeStr = meta.time;
      if (!timeStr) {
        var metaSpans = el.querySelectorAll("span[dir='auto'], span");
        for (var k = metaSpans.length - 1; k >= 0; k--) {
          var cand = cleanText(metaSpans[k].textContent);
          if (/^\d{1,2}:\d{2}(\s?[AP]M)?$/i.test(cand)) {
            timeStr = cand;
            break;
          }
        }
      }

      collected.push({
        fromMe: fromMe,
        sender: fromMe ? "You" : (meta.sender || ""),
        text: text.substring(0, 1200),
        time: timeStr
      });
    }

    return collected;
  }

  function pushFullState() {
    var loggedIn = isLoggedIn();
    var chats = loggedIn ? extractChats() : [];
    var activeChat = loggedIn ? getActiveChatTitle() : "";
    var messages = loggedIn ? extractMessages(20) : [];

    postToContent({
      type: "STATE_SNAPSHOT",
      loggedIn: loggedIn,
      activeChat: activeChat,
      chats: chats,
      messages: messages
    });
  }

  // -------------------------------------------------------------------
  // 3. SELECT A CHAT & SEND A SINGLE CLEAN REPLY
  // -------------------------------------------------------------------
  function simulateRowClick(el) {
    if (!el) return;
    var opts = { bubbles: true, cancelable: true, view: window, button: 0 };
    try { el.dispatchEvent(new MouseEvent("mousedown", opts)); } catch (e) {}
    try { el.dispatchEvent(new MouseEvent("mouseup", opts)); } catch (e) {}
    try { el.dispatchEvent(new MouseEvent("click", opts)); } catch (e) {}
  }

  function selectChatByTitle(targetTitle) {
    if (!targetTitle) {
      pushFullState();
      return false;
    }

    var needle = cleanText(targetTitle).toLowerCase();
    var rows = getChatRows();
    var matchRow = null;

    for (var i = 0; i < rows.length; i++) {
      var t = extractChatTitleFromRow(rows[i].el).toLowerCase();
      if (t === needle) {
        matchRow = rows[i].el;
        break;
      }
    }

    if (!matchRow) {
      for (var j = 0; j < rows.length; j++) {
        var t2 = extractChatTitleFromRow(rows[j].el).toLowerCase();
        if (t2 && (t2.indexOf(needle) !== -1 || needle.indexOf(t2) !== -1)) {
          matchRow = rows[j].el;
          break;
        }
      }
    }

    if (!matchRow) {
      pushFullState();
      return false;
    }

    var clickTarget = matchRow.querySelector("span[title]") || matchRow;
    simulateRowClick(clickTarget);

    setTimeout(pushFullState, 300);
    setTimeout(pushFullState, 750);
    return true;
  }

  function findComposerBox() {
    var selectors = [
      '#main footer div[contenteditable="true"][role="textbox"]',
      '#main footer div[data-lexical-editor="true"]',
      '#main footer div[contenteditable="true"]'
    ];
    for (var i = 0; i < selectors.length; i++) {
      var el = document.querySelector(selectors[i]);
      if (el) return el;
    }
    return null;
  }

  function findSendButton() {
    var selectors = [
      '#main footer button[aria-label="Send"]',
      '#main footer button[data-testid="send"]',
      '#main footer [data-icon="wds-ic-send-filled"]',
      '#main footer [data-icon="send"]'
    ];
    for (var i = 0; i < selectors.length; i++) {
      var el = document.querySelector(selectors[i]);
      if (el) {
        return el.closest ? (el.closest("button") || el) : el;
      }
    }
    return null;
  }

  function focusComposerEnd(box) {
    box.focus();
    try {
      var range = document.createRange();
      range.selectNodeContents(box);
      range.collapse(false);
      var sel = window.getSelection();
      if (sel) {
        sel.removeAllRanges();
        sel.addRange(range);
      }
    } catch (e) {}
  }

  // Tries ONE insertion method at a time and waits for Lexical to update
  // so the text is NEVER inserted multiple times.
  function insertTextAsync(box, text, doneCallback) {
    focusComposerEnd(box);

    if (cleanText(box.textContent).length > 0) {
      try {
        document.execCommand("selectAll", false, null);
        document.execCommand("delete", false, null);
      } catch (e) {}
    }

    // Method 1: Synthetic Paste (cleanest for WhatsApp Lexical editor)
    try {
      var dt = new DataTransfer();
      dt.setData("text/plain", text);
      var pasteEvt = new ClipboardEvent("paste", {
        clipboardData: dt,
        bubbles: true,
        cancelable: true
      });
      box.dispatchEvent(pasteEvt);
    } catch (e) {}

    setTimeout(function () {
      if (cleanText(box.textContent).length > 0) {
        doneCallback(true);
        return;
      }

      // Method 2: Only runs if Method 1 left the box completely empty
      focusComposerEnd(box);
      try {
        document.execCommand("insertText", false, text);
      } catch (e) {}

      setTimeout(function () {
        if (cleanText(box.textContent).length > 0) {
          doneCallback(true);
          return;
        }

        // Method 3: Last-resort fallback only if still empty
        focusComposerEnd(box);
        try {
          box.dispatchEvent(new InputEvent("beforeinput", {
            bubbles: true,
            cancelable: true,
            inputType: "insertText",
            data: text
          }));
        } catch (e) {}

        setTimeout(function () {
          doneCallback(cleanText(box.textContent).length > 0);
        }, 120);
      }, 140);
    }, 140);
  }

  function sendTextToActiveChat(text, targetChat) {
    var msgText = String(text || "").trim();
    if (!msgText) return;

    // Prevent accidental double-sending while a send is already running
    if (isSendingMessage) return;
    isSendingMessage = true;

    var releaseLock = function () {
      setTimeout(function () {
        isSendingMessage = false;
      }, 500);
    };

    var doSend = function () {
      var box = findComposerBox();
      if (!box) {
        releaseLock();
        postToContent({
          type: "SEND_RESULT",
          ok: false,
          error: "Open or select a chat first before sending."
        });
        return;
      }

      insertTextAsync(box, msgText, function (inserted) {
        if (!inserted) {
          releaseLock();
          postToContent({
            type: "SEND_RESULT",
            ok: false,
            error: "Could not type into WhatsApp box. Click Sync and try again."
          });
          return;
        }

        var sendBtn = findSendButton();
        if (sendBtn && typeof sendBtn.click === "function") {
          sendBtn.click();
        } else {
          var enterOpts = {
            key: "Enter",
            code: "Enter",
            keyCode: 13,
            which: 13,
            bubbles: true,
            cancelable: true
          };
          box.dispatchEvent(new KeyboardEvent("keydown", enterOpts));
        }

        postToContent({
          type: "SEND_RESULT",
          ok: true
        });

        releaseLock();
        setTimeout(pushFullState, 400);
        setTimeout(pushFullState, 1000);
      });
    };

    var currentTitle = getActiveChatTitle();
    if (targetChat && cleanText(targetChat).toLowerCase() !== cleanText(currentTitle).toLowerCase()) {
      selectChatByTitle(targetChat);
      setTimeout(doSend, 450);
    } else {
      doSend();
    }
  }

  // -------------------------------------------------------------------
  // 4. LIVE MUTATION OBSERVER (Keeps Mini Messenger synced in real time)
  // -------------------------------------------------------------------
  var syncTimer = null;
  function scheduleSync(delayMs) {
    if (syncTimer) return;
    syncTimer = setTimeout(function () {
      syncTimer = null;
      if (isLoggedIn()) {
        pushFullState();
      }
    }, delayMs || 700);
  }

  var observerAttached = false;
  function attachObserverIfReady() {
    if (observerAttached) return;
    var appRoot = document.querySelector("#app");
    if (!appRoot) return;
    observerAttached = true;

    var obs = new MutationObserver(function () {
      scheduleSync(800);
    });
    obs.observe(appRoot, { childList: true, subtree: true });
    scheduleSync(500);
  }

  setInterval(attachObserverIfReady, 2000);

  // -------------------------------------------------------------------
  // 5. COMMAND LISTENER FROM content.js
  // -------------------------------------------------------------------
  window.addEventListener("message", function (event) {
    if (event.source !== window) return;
    var data = event.data;
    if (!data || data.source !== "WA_TRAY_CMD") return;

    if (data.type === "CONFIG") {
      if (typeof data.useCustomToast === "boolean") {
        cfg.useCustomToast = data.useCustomToast;
      }
    } else if (data.type === "REQUEST_SYNC") {
      pushFullState();
    } else if (data.type === "SELECT_CHAT") {
      selectChatByTitle(data.title || "");
    } else if (data.type === "SEND_MESSAGE") {
      sendTextToActiveChat(data.text || "", data.chatTitle || "");
    }
  });
})();
