(function () {
  "use strict";

  if (window.__WA_TRAY_HOOKED__) return;
  window.__WA_TRAY_HOOKED__ = true;

  var cfg = {
    useCustomToast: true
  };

  var thumbCache = {};       // cacheKey -> base64 JPEG thumbnail
  var emojiIconCache = {};   // emoji string -> base64 PNG (24x24 verified non-transparent)
  var mediaNodeMap = {};     // mediaId -> { el, type, dataId }
  var isFetchingMedia = false;
  var isSendingMessage = false;
  var lastSentText = "";
  var lastSentAt = 0;
  var wasLoggedIn = false;

  function postToContent(payload) {
    try {
      payload.source = "WA_TRAY_BRIDGE";
      window.postMessage(payload, "https://web.whatsapp.com");
    } catch (e) {}
  }

  // -------------------------------------------------------------------
  // 1. NOTIFICATION HOOK
  // -------------------------------------------------------------------
  function relayNotification(title, options) {
    var opts = options || {};
    postToContent({
      type: "NOTIFICATION",
      title: String(title || "WhatsApp"),
      body: String(opts.body || ""),
      tag: String(opts.tag || "")
    });
    scheduleSync(500);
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
  // 2. HELPERS: TEXT, VERIFIED FULL-COLOR EMOJI PNG & THUMBNAIL CAPTURE
  // -------------------------------------------------------------------
  function cleanText(str) {
    if (!str) return "";
    return String(str).replace(/\u200e|\u200f|\u202a|\u202c/g, "").replace(/\s+/g, " ").trim();
  }

  function isLoggedIn() {
    return Boolean(document.querySelector("#pane-side"));
  }

  function findUseHereButton() {
    var bodyText = (document.body && document.body.innerText) ? document.body.innerText.toLowerCase() : "";
    if (bodyText.indexOf("open in another window") === -1 && bodyText.indexOf("use here") === -1) {
      return null;
    }
    var btns = document.querySelectorAll('button, div[role="button"]');
    for (var i = 0; i < btns.length; i++) {
      var txt = cleanText(btns[i].textContent).toLowerCase();
      if (txt === "use here") {
        return btns[i];
      }
    }
    return null;
  }

  function isSessionConflictScreen() {
    return Boolean(!isLoggedIn() && findUseHereButton());
  }

  function canvasHasVisiblePixels(ctx, w, h) {
    try {
      var data = ctx.getImageData(0, 0, w, h).data;
      var nonEmpty = 0;
      for (var i = 3; i < data.length; i += 4) {
        if (data[i] > 24) {
          nonEmpty++;
          if (nonEmpty >= 8) return true;
        }
      }
    } catch (e) {}
    return false;
  }

  function renderEmojiToPngBase64(emojiStr, sourceImgEl) {
    if (!emojiStr) return "";
    if (emojiIconCache[emojiStr]) return emojiIconCache[emojiStr];

    // 1. Only copy sourceImgEl if it is a real raster image (>=12px), NEVER WhatsApp's 1x1 blank spacer GIF!
    if (sourceImgEl && sourceImgEl.complete && sourceImgEl.naturalWidth >= 12 && sourceImgEl.naturalHeight >= 12) {
      var src = sourceImgEl.src || "";
      if (src.indexOf("data:image/gif;base64,R0lGOD") !== 0) {
        try {
          var cImg = document.createElement("canvas");
          cImg.width = 24;
          cImg.height = 24;
          var ctxImg = cImg.getContext("2d");
          ctxImg.clearRect(0, 0, 24, 24);
          ctxImg.drawImage(sourceImgEl, 2, 2, 20, 20);
          if (canvasHasVisiblePixels(ctxImg, 24, 24)) {
            var u1 = cImg.toDataURL("image/png");
            if (u1 && u1.indexOf("base64,") !== -1) {
              emojiIconCache[emojiStr] = u1.split("base64,")[1];
              return emojiIconCache[emojiStr];
            }
          }
        } catch (e) {}
      }
    }

    // 2. Primary full-color path: render emoji directly using r3dfox/Firefox's built-in Twemoji Mozilla color font
    try {
      var c = document.createElement("canvas");
      c.width = 24;
      c.height = 24;
      var ctx = c.getContext("2d");
      ctx.clearRect(0, 0, 24, 24);
      ctx.textAlign = "center";
      ctx.textBaseline = "middle";
      ctx.fillStyle = "#ffffff";
      ctx.font = "19px 'Twemoji Mozilla', 'Segoe UI Emoji', 'Apple Color Emoji', 'Noto Color Emoji', sans-serif";
      ctx.fillText(emojiStr, 12, 13);

      if (canvasHasVisiblePixels(ctx, 24, 24)) {
        var u2 = c.toDataURL("image/png");
        if (u2 && u2.indexOf("base64,") !== -1) {
          emojiIconCache[emojiStr] = u2.split("base64,")[1];
          return emojiIconCache[emojiStr];
        }
      }
    } catch (e) {}

    return "";
  }

  function captureElementThumbnail(mediaEl, cacheKey, maxW) {
    if (!mediaEl) return "";
    if (cacheKey && thumbCache[cacheKey]) return thumbCache[cacheKey];

    try {
      var w = 0;
      var h = 0;
      if (mediaEl.tagName === "IMG") {
        if (!mediaEl.complete || !mediaEl.naturalWidth || !mediaEl.naturalHeight) return "";
        w = mediaEl.naturalWidth;
        h = mediaEl.naturalHeight;
      } else if (mediaEl.tagName === "VIDEO") {
        if (!mediaEl.videoWidth || !mediaEl.videoHeight) return "";
        w = mediaEl.videoWidth;
        h = mediaEl.videoHeight;
      } else {
        return "";
      }

      if (w < 36 || h < 36) return "";

      var targetW = Math.min(maxW || 210, w);
      var scale = targetW / w;
      var targetH = Math.max(24, Math.round(h * scale));
      if (targetH > 260) {
        scale = 260 / h;
        targetH = 260;
        targetW = Math.max(24, Math.round(w * scale));
      }

      var c = document.createElement("canvas");
      c.width = targetW;
      c.height = targetH;
      var ctx = c.getContext("2d");
      ctx.drawImage(mediaEl, 0, 0, targetW, targetH);

      var dataUrl = c.toDataURL("image/jpeg", 0.72);
      if (dataUrl && dataUrl.indexOf("base64,") !== -1) {
        var b64 = dataUrl.split("base64,")[1];
        if (cacheKey) {
          var keys = Object.keys(thumbCache);
          if (keys.length > 80) delete thumbCache[keys[0]];
          thumbCache[cacheKey] = b64;
        }
        return b64;
      }
    } catch (e) {}
    return "";
  }

  function isRealMediaImg(img) {
    if (!img || !img.src) return false;
    var src = img.src;
    if (img.classList && img.classList.contains("emoji")) return false;
    if (src.indexOf("data:image/gif;base64,R0lGOD") === 0) return false;
    if (src.indexOf("pps.whatsapp.net") !== -1) return false;
    if (src.indexOf("blob:") === 0 || src.indexOf("data:image/") === 0) {
      var rect = img.getBoundingClientRect ? img.getBoundingClientRect() : null;
      var nw = img.naturalWidth || (rect ? rect.width : 0);
      var nh = img.naturalHeight || (rect ? rect.height : 0);
      if (nw >= 40 && nh >= 40) return true;
      if (rect && rect.width >= 70 && rect.height >= 50) return true;
    }
    return false;
  }

  // -------------------------------------------------------------------
  // 3. SERVER STATUS & CONTACT ONLINE / TYPING STATUS
  // -------------------------------------------------------------------
  function getServerStatus() {
    if (typeof navigator !== "undefined" && navigator.onLine === false) {
      return { state: "offline", label: "Offline (No Internet)" };
    }

    if (isSessionConflictScreen()) {
      return { state: "warning", label: "Paused (Open Elsewhere)" };
    }

    var side = document.querySelector("#side");
    if (side) {
      var sideText = (side.innerText || "").toLowerCase();
      if (sideText.indexOf("computer not connected") !== -1) {
        return { state: "offline", label: "Computer Not Connected" };
      }
      if (sideText.indexOf("phone not connected") !== -1) {
        return { state: "warning", label: "Phone Not Connected" };
      }
      if (sideText.indexOf("trying to reach phone") !== -1 || sideText.indexOf("reconnecting") !== -1) {
        return { state: "warning", label: "Reconnecting to Server..." };
      }
      if (sideText.indexOf("connecting") !== -1 && !document.querySelector("#pane-side")) {
        return { state: "warning", label: "Connecting..." };
      }
    }

    if (isLoggedIn()) {
      return { state: "online", label: "Server: Online" };
    }
    return { state: "connecting", label: "Server: Waiting for Login" };
  }

  function getActiveChatTitle() {
    var header = document.querySelector("#main header");
    if (!header) return "";

    var titled = header.querySelector('span[dir="auto"][title], span[title]');
    if (titled) {
      var t = cleanText(titled.getAttribute("title"));
      if (t && !/^(click here|online|typing|last seen|recording)/i.test(t)) {
        return t;
      }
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

  function getActiveChatPresence(activeTitle) {
    var result = { text: "", isOnline: false, isTyping: false };
    var header = document.querySelector("#main header");
    if (!header) return result;

    var candidates = [];
    var els = header.querySelectorAll('span[title], span[dir="auto"], div[title]');
    for (var i = 0; i < els.length; i++) {
      var el = els[i];
      var val = cleanText(el.getAttribute("title") || el.textContent);
      if (!val) continue;
      if (activeTitle && val.toLowerCase() === activeTitle.toLowerCase()) continue;
      if (/^click here for/i.test(val)) continue;
      if (/^(search|menu|voice call|video call|profile details)/i.test(val)) continue;
      candidates.push(val);
    }

    for (var a = 0; a < candidates.length; a++) {
      if (/\b(typing|recording)\b/i.test(candidates[a])) {
        result.text = candidates[a];
        result.isOnline = true;
        result.isTyping = true;
        return result;
      }
    }

    for (var b = 0; b < candidates.length; b++) {
      if (/^online$/i.test(candidates[b]) || /\bonline\b/i.test(candidates[b])) {
        result.text = candidates[b];
        result.isOnline = true;
        return result;
      }
    }

    for (var c = 0; c < candidates.length; c++) {
      if (/^last seen/i.test(candidates[c])) {
        result.text = candidates[c];
        return result;
      }
    }

    for (var d = 0; d < candidates.length; d++) {
      if (candidates[d].length > 1 && candidates[d].length < 80) {
        result.text = candidates[d];
        return result;
      }
    }

    return result;
  }

  // -------------------------------------------------------------------
  // 4. CHAT LIST READER
  // -------------------------------------------------------------------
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

      var isTyping = /\b(typing|recording)\b/i.test(preview);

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
        selected: selected,
        isTyping: isTyping
      });
    }

    return chats;
  }

  // -------------------------------------------------------------------
  // 5. RECEIPTS, REACTIONS, MESSAGES & MEDIA EXTRACTOR
  // -------------------------------------------------------------------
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
    if (el.classList.contains("message-out") || el.querySelector(".message-out") || (el.closest && el.closest(".message-out"))) {
      return true;
    }
    if (el.classList.contains("message-in") || el.querySelector(".message-in") || (el.closest && el.closest(".message-in"))) {
      return false;
    }

    var idHolder = el.hasAttribute("data-id")
      ? el
      : (el.closest ? el.closest("[data-id]") : null) || el.querySelector("[data-id]");
    if (idHolder) {
      var did = idHolder.getAttribute("data-id") || "";
      if (did.indexOf("true_") === 0) return true;
      if (did.indexOf("false_") === 0) return false;
    }

    if (el.querySelector('[data-icon="msg-dblcheck"], [data-icon="msg-check"], [data-icon="msg-time"], [data-testid="msg-dblcheck"], [data-testid="msg-check"], [aria-label*="Delivered" i], [aria-label*="Read" i], [aria-label*="Sent" i]')) {
      return true;
    }

    return false;
  }

  function isElementBlueColored(el) {
    if (!el || typeof window.getComputedStyle !== "function") return false;
    var nodesToCheck = [el];
    if (el.parentElement) nodesToCheck.push(el.parentElement);
    var svg = el.querySelector("svg");
    if (svg) nodesToCheck.push(svg);
    var path = el.querySelector("path");
    if (path) nodesToCheck.push(path);

    for (var i = 0; i < nodesToCheck.length; i++) {
      try {
        var cs = window.getComputedStyle(nodesToCheck[i]);
        var colStr = cs.color || "";
        var fillStr = cs.fill || "";
        var vals = [colStr, fillStr];
        for (var v = 0; v < vals.length; v++) {
          var m = /rgba?\(\s*(\d+)\s*,\s*(\d+)\s*,\s*(\d+)/i.exec(vals[v]);
          if (m) {
            var r = parseInt(m[1], 10);
            var g = parseInt(m[2], 10);
            var b = parseInt(m[3], 10);
            if (b >= 170 && b - r >= 65 && g >= 110) {
              return true;
            }
          }
        }
      } catch (e) {}
    }
    return false;
  }

  function extractReceiptStatus(el, fromMe) {
    if (!fromMe) return "";

    var ariaNodes = el.querySelectorAll("[aria-label]");
    for (var i = ariaNodes.length - 1; i >= 0; i--) {
      var label = cleanText(ariaNodes[i].getAttribute("aria-label")).toLowerCase();
      if (!label) continue;
      if (label === "read" || label === "played" || /^read\b/.test(label)) return "read";
      if (label === "delivered" || /^delivered\b/.test(label)) return "delivered";
      if (label === "sent" || /^sent\b/.test(label)) return "sent";
      if (label === "pending" || /^pending\b/.test(label)) return "pending";
    }

    var dbl = el.querySelector('[data-icon*="dblcheck"], [data-testid*="dblcheck"]');
    if (dbl) {
      var dIcon = (dbl.getAttribute("data-icon") || "").toLowerCase();
      var dTest = (dbl.getAttribute("data-testid") || "").toLowerCase();
      var parentAria = (dbl.parentElement && dbl.parentElement.getAttribute("aria-label")) ? dbl.parentElement.getAttribute("aria-label").toLowerCase() : "";
      if (dIcon.indexOf("ack") !== -1 || dTest.indexOf("ack") !== -1 || parentAria.indexOf("read") !== -1 || parentAria.indexOf("played") !== -1 || isElementBlueColored(dbl)) {
        return "read";
      }
      return "delivered";
    }

    var single = el.querySelector('[data-icon="msg-check"], [data-icon="status-check"], [data-testid="msg-check"]');
    if (single) return "sent";

    var pending = el.querySelector('[data-icon="msg-time"], [data-icon="status-time"], [data-testid="msg-time"]');
    if (pending) return "pending";

    return "sent";
  }

  function getStableDataId(el, fallbackIdx) {
    var idHolder = el.hasAttribute("data-id")
      ? el
      : (el.closest ? el.closest("[data-id]") : null) || el.querySelector("[data-id]");
    if (idHolder) {
      var did = idHolder.getAttribute("data-id");
      if (did) return did;
    }
    return "msg_" + fallbackIdx;
  }

  function extractReactions(el, usedEmojis) {
    var reactions = [];
    var seen = {};

    var scope = (el.closest && el.closest('[role="row"]')) || el.parentElement || el;
    var reactionBtns = scope.querySelectorAll(
      'button[aria-label*="reaction" i], span[aria-label*="reaction" i], [data-testid*="reaction"], button[aria-label*="reacted" i]'
    );

    for (var i = 0; i < reactionBtns.length; i++) {
      var btn = reactionBtns[i];
      var aria = cleanText(btn.getAttribute("aria-label") || "");
      if (/^(react|add reaction|react to message)$/i.test(aria)) continue;

      var imgs = btn.querySelectorAll("img[alt]");
      var btnText = cleanText(btn.textContent || "");
      var countMatch = /\b(\d+)\b/.exec(btnText);
      var parsedCount = countMatch ? parseInt(countMatch[1], 10) : 1;

      if (imgs.length > 0) {
        for (var j = 0; j < imgs.length; j++) {
          var em = cleanText(imgs[j].getAttribute("alt"));
          if (!em || em.length > 8) continue;
          if (!seen[em]) {
            seen[em] = true;
            reactions.push({
              emoji: em,
              count: imgs.length === 1 ? parsedCount : 1
            });
            usedEmojis[em] = imgs[j];
          }
        }
      } else {
        var stripped = btnText.replace(/\d+/g, "").trim();
        if (!stripped && aria) {
          var am = /reaction[s]?\s+([^\s,]+)/i.exec(aria);
          if (am) stripped = am[1];
        }
        if (stripped && stripped.length <= 8 && !/^[a-zA-Z0-9\s.,!?]+$/.test(stripped)) {
          if (!seen[stripped]) {
            seen[stripped] = true;
            reactions.push({ emoji: stripped, count: parsedCount });
            if (!usedEmojis[stripped]) usedEmojis[stripped] = null;
          }
        }
      }
    }

    return reactions;
  }

  function extractMessages(maxCount, usedEmojis) {
    var limit = maxCount || 20;
    var main = document.querySelector("#main");
    if (!main) return [];

    var nodes = main.querySelectorAll("div.message-in, div.message-out");
    if (!nodes || nodes.length === 0) {
      nodes = main.querySelectorAll('[data-id^="true_"], [data-id^="false_"]');
    }
    if (!nodes || nodes.length === 0) {
      nodes = main.querySelectorAll("[data-id]");
    }

    var collected = [];
    var startIdx = Math.max(0, nodes.length - limit);
    var nextMediaMap = {};

    for (var i = startIdx; i < nodes.length; i++) {
      var el = nodes[i];
      var fromMe = detectFromMe(el);
      var dataId = getStableDataId(el, i);

      var copyable = el.querySelector("[data-pre-plain-text]");
      var meta = parsePrePlainText(copyable ? copyable.getAttribute("data-pre-plain-text") : "");

      var textParts = [];
      var selectable = el.querySelectorAll("span.selectable-text");
      for (var j = 0; j < selectable.length; j++) {
        var sp = selectable[j];
        if (sp.closest && sp.closest('[aria-label*="Quoted" i], .quoted-mention')) {
          continue;
        }
        // Skip nested selectable-text spans so the same text/link is never extracted twice
        if (sp.parentElement && sp.parentElement.closest && sp.parentElement.closest("span.selectable-text")) {
          continue;
        }
        var clone = sp.cloneNode(true);
        var inlineEmojis = clone.querySelectorAll("img[alt]");
        for (var eIdx = 0; eIdx < inlineEmojis.length; eIdx++) {
          var rep = document.createTextNode(inlineEmojis[eIdx].getAttribute("alt") || "");
          inlineEmojis[eIdx].parentNode.replaceChild(rep, inlineEmojis[eIdx]);
        }
        var part = clone.innerText || clone.textContent || "";
        part = part.replace(/\u200e|\u200f/g, "").trim();
        if (part) textParts.push(part);
      }

      var text = textParts.join("\n").trim();

      var mediaType = "";
      var mediaThumb = "";
      var mediaId = "";

      var videoEl = el.querySelector("video");
      var hasVideoIcon = Boolean(el.querySelector('[data-icon*="video"], [data-icon="media-play"], [data-icon="gif"], [aria-label*="Play video" i], [aria-label*="Play GIF" i]'));
      var hasAudioIcon = Boolean(el.querySelector('[data-icon*="ptt"], [data-icon*="audio"], audio, [aria-label*="Voice message" i]'));
      var hasDocIcon = Boolean(el.querySelector('[data-icon*="document"], [data-icon*="doc-"]'));

      var imgs = el.querySelectorAll("img");
      var bestImg = null;
      var bestArea = 0;
      for (var imgIdx = 0; imgIdx < imgs.length; imgIdx++) {
        var candidate = imgs[imgIdx];
        if (candidate.closest && candidate.closest('[aria-label*="Quoted" i], .quoted-mention')) continue;
        if (!isRealMediaImg(candidate)) continue;
        var rect = candidate.getBoundingClientRect ? candidate.getBoundingClientRect() : null;
        var area = rect ? (rect.width * rect.height) : ((candidate.naturalWidth || 0) * (candidate.naturalHeight || 0));
        if (area >= bestArea) {
          bestArea = area;
          bestImg = candidate;
        }
      }

      if (videoEl || hasVideoIcon) {
        mediaType = el.querySelector('[data-icon="gif"], [aria-label*="GIF" i]') ? "gif" : "video";
        mediaId = dataId;
        var vKey = mediaId + "|v|" + (bestImg ? bestImg.src.substring(0, 64) : (videoEl ? (videoEl.currentSrc || videoEl.src || "") : ""));
        if (bestImg) mediaThumb = captureElementThumbnail(bestImg, vKey, 220);
        else if (videoEl) mediaThumb = captureElementThumbnail(videoEl, vKey, 220);
        nextMediaMap[mediaId] = { el: el, type: mediaType, dataId: dataId };
      } else if (bestImg) {
        var isSticker = Boolean(el.querySelector('[data-testid*="sticker"], [aria-label*="sticker" i]')) ||
          (bestImg.src && bestImg.src.indexOf("webp") !== -1);
        mediaType = isSticker ? "sticker" : "photo";
        mediaId = dataId;
        var pKey = mediaId + "|p|" + bestImg.src.substring(0, 64);
        mediaThumb = captureElementThumbnail(bestImg, pKey, 220);
        nextMediaMap[mediaId] = { el: el, type: mediaType, dataId: dataId };
      } else if (hasAudioIcon) {
        mediaType = "audio";
        if (!text) text = "[Voice message]";
      } else if (hasDocIcon) {
        mediaType = "document";
        if (!text) text = "[Document]";
      }

      if (!text && !mediaType) continue;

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

      var receipt = extractReceiptStatus(el, fromMe);
      var reactions = extractReactions(el, usedEmojis);

      collected.push({
        id: dataId,
        fromMe: fromMe,
        sender: fromMe ? "You" : (meta.sender || ""),
        text: text.substring(0, 1200),
        time: timeStr,
        receipt: receipt,
        mediaType: mediaType,
        mediaId: mediaId,
        mediaThumb: mediaThumb,
        reactions: reactions
      });
    }

    mediaNodeMap = nextMediaMap;
    return collected;
  }

  function pushFullState() {
    if (isFetchingMedia) return;

    var loggedIn = isLoggedIn();
    var conflict = isSessionConflictScreen();
    var server = getServerStatus();
    var chats = loggedIn ? extractChats() : [];
    var activeChat = loggedIn ? getActiveChatTitle() : "";
    var presence = loggedIn ? getActiveChatPresence(activeChat) : { text: "", isOnline: false, isTyping: false };

    var usedEmojis = {};
    var messages = loggedIn ? extractMessages(20, usedEmojis) : [];

    var emojiIcons = {};
    var emojiKeys = Object.keys(usedEmojis);
    for (var i = 0; i < emojiKeys.length; i++) {
      var em = emojiKeys[i];
      var b64 = renderEmojiToPngBase64(em, usedEmojis[em]);
      if (b64) emojiIcons[em] = b64;
    }

    postToContent({
      type: "STATE_SNAPSHOT",
      loggedIn: loggedIn,
      sessionConflict: conflict,
      serverState: server.state,
      serverLabel: server.label,
      activeChat: activeChat,
      activeChatStatus: presence.text,
      activeChatOnline: presence.isOnline,
      activeChatTyping: presence.isTyping,
      chats: chats,
      messages: messages,
      emojiIcons: emojiIcons
    });
  }

  function clickUseHereIfPresent() {
    var btn = findUseHereButton();
    if (btn) {
      simulateClick(btn);
      setTimeout(pushFullState, 600);
      setTimeout(pushFullState, 1600);
      return true;
    }
    pushFullState();
    return false;
  }

  // -------------------------------------------------------------------
  // 6. FULL-RES PHOTO & VIDEO FETCHER
  // -------------------------------------------------------------------
  function arrayBufferToBase64(buffer) {
    var bytes = new Uint8Array(buffer);
    var chunkSize = 0x8000;
    var parts = [];
    for (var i = 0; i < bytes.length; i += chunkSize) {
      parts.push(String.fromCharCode.apply(null, bytes.subarray(i, i + chunkSize)));
    }
    return btoa(parts.join(""));
  }

  function streamBase64ToHost(requestId, mediaType, mime, base64Data) {
    var chunkSize = 512 * 1024;
    var total = Math.max(1, Math.ceil(base64Data.length / chunkSize));

    for (var idx = 0; idx < total; idx++) {
      var slice = base64Data.slice(idx * chunkSize, (idx + 1) * chunkSize);
      postToContent({
        type: "MEDIA_CHUNK",
        requestId: requestId,
        mediaType: mediaType,
        mime: mime,
        index: idx,
        total: total,
        data: slice
      });
    }
  }

  function closeWhatsAppMediaLightbox() {
    var closeSelectors = [
      'div[role="button"][aria-label="Close"]',
      'button[aria-label="Close"]',
      '[data-testid="media-viewer-close"]',
      '[data-icon="x-viewer"]',
      '[data-icon="x"]'
    ];
    for (var i = 0; i < closeSelectors.length; i++) {
      var btn = document.querySelector(closeSelectors[i]);
      if (btn && !btn.closest("#main") && !btn.closest("#side")) {
        simulateClick(btn);
        return;
      }
    }
    try {
      document.dispatchEvent(new KeyboardEvent("keydown", {
        key: "Escape",
        code: "Escape",
        keyCode: 27,
        which: 27,
        bubbles: true,
        cancelable: true
      }));
    } catch (e) {}
  }

  function findLightboxMedia(mediaType) {
    if (mediaType === "video" || mediaType === "gif") {
      var vids = document.querySelectorAll("video");
      for (var i = 0; i < vids.length; i++) {
        var v = vids[i];
        var src = v.currentSrc || v.src || "";
        if (!src) {
          var sEl = v.querySelector("source[src]");
          if (sEl) src = sEl.src || "";
        }
        if (src && (src.indexOf("blob:") === 0 || src.indexOf("http") === 0)) {
          try {
            v.muted = true;
            v.pause();
          } catch (e) {}
          return { el: v, src: src };
        }
      }
      return null;
    }

    var imgs = document.querySelectorAll('img[src^="blob:"]');
    var best = null;
    var bestScore = 0;
    for (var j = 0; j < imgs.length; j++) {
      var img = imgs[j];
      if (img.closest && (img.closest("#side") || img.closest("#pane-side"))) continue;
      if (!img.complete || img.naturalWidth < 120) continue;
      var inOverlay = !(img.closest && img.closest("#main"));
      var score = (img.naturalWidth * img.naturalHeight) + (inOverlay ? 50000000 : 0);
      if (score > bestScore) {
        bestScore = score;
        best = { el: img, src: img.src, inOverlay: inOverlay };
      }
    }
    return best;
  }

  function fetchUrlAndStream(requestId, mediaType, srcUrl, closeOverlayAfter) {
    postToContent({
      type: "MEDIA_STATUS",
      requestId: requestId,
      status: "Downloading media from WhatsApp..."
    });

    fetch(srcUrl)
      .then(function (resp) { return resp.blob(); })
      .then(function (blob) {
        var mime = blob.type || (mediaType === "video" || mediaType === "gif" ? "video/mp4" : "image/jpeg");
        if (blob.size > 40 * 1024 * 1024) {
          throw new Error("Video is larger than 40 MB. Click 'r3dfox' to watch it directly.");
        }
        return blob.arrayBuffer().then(function (buf) {
          return { buf: buf, mime: mime };
        });
      })
      .then(function (res) {
        var b64 = arrayBufferToBase64(res.buf);
        if (closeOverlayAfter) setTimeout(closeWhatsAppMediaLightbox, 120);
        streamBase64ToHost(requestId, mediaType, res.mime, b64);
        isFetchingMedia = false;
      })
      .catch(function (err) {
        if (closeOverlayAfter) setTimeout(closeWhatsAppMediaLightbox, 120);
        isFetchingMedia = false;
        postToContent({
          type: "MEDIA_ERROR",
          requestId: requestId,
          error: (err && err.message) ? err.message : "Could not read media from WhatsApp."
        });
      });
  }

  function handleRequestMedia(requestId, mediaId, mediaType) {
    var entry = mediaNodeMap[mediaId];
    var msgEl = entry ? entry.el : null;

    if (!msgEl || !document.contains(msgEl)) {
      var allId = document.querySelectorAll("[data-id]");
      for (var i = 0; i < allId.length; i++) {
        if (allId[i].getAttribute("data-id") === mediaId) {
          msgEl = allId[i];
          break;
        }
      }
    }

    if (!msgEl) {
      postToContent({
        type: "MEDIA_ERROR",
        requestId: requestId,
        error: "Message is no longer loaded in WhatsApp. Click Sync and try again."
      });
      return;
    }

    isFetchingMedia = true;
    postToContent({
      type: "MEDIA_STATUS",
      requestId: requestId,
      status: mediaType === "video" || mediaType === "gif"
        ? "Decrypting video in WhatsApp..."
        : "Loading full-resolution photo..."
    });

    if (mediaType === "video" || mediaType === "gif") {
      var inlineVid = msgEl.querySelector("video");
      if (inlineVid) {
        var vSrc = inlineVid.currentSrc || inlineVid.src || "";
        if (!vSrc) {
          var sEl = inlineVid.querySelector("source[src]");
          if (sEl) vSrc = sEl.src || "";
        }
        if (vSrc && vSrc.indexOf("blob:") === 0) {
          fetchUrlAndStream(requestId, mediaType, vSrc, false);
          return;
        }
      }
    }

    if (mediaType === "sticker") {
      var stImg = msgEl.querySelector('img[src^="blob:"], img[src^="data:image/"]');
      if (stImg && stImg.src) {
        fetchUrlAndStream(requestId, "photo", stImg.src, false);
        return;
      }
    }

    var clickTarget = null;
    if (mediaType === "video" || mediaType === "gif") {
      clickTarget =
        msgEl.querySelector('[data-icon="media-play"], [aria-label*="Play" i], [data-testid*="media-play"], [data-icon*="download"]') ||
        msgEl.querySelector('img[src^="blob:"], img[src^="data:image/"]') ||
        msgEl;
    } else {
      clickTarget =
        msgEl.querySelector('img[src^="blob:"], img[src^="data:image/"]') ||
        msgEl;
    }

    if (clickTarget && clickTarget.closest && clickTarget.closest('div[role="button"], button')) {
      simulateClick(clickTarget.closest('div[role="button"], button'));
    }
    simulateClick(clickTarget);

    var maxAttempts = (mediaType === "video" || mediaType === "gif") ? 64 : 24;
    var attempts = 0;

    var timer = setInterval(function () {
      attempts++;

      var found = findLightboxMedia(mediaType);
      if (found && found.src) {
        if (mediaType === "photo" && !found.inOverlay && attempts < 10) return;
        clearInterval(timer);
        fetchUrlAndStream(requestId, mediaType, found.src, true);
        return;
      }

      if (attempts >= maxAttempts) {
        clearInterval(timer);
        closeWhatsAppMediaLightbox();

        if (mediaType === "photo") {
          var fallbackImg = msgEl.querySelector('img[src^="blob:"], img[src^="data:image/"]');
          if (fallbackImg && fallbackImg.src) {
            fetchUrlAndStream(requestId, "photo", fallbackImg.src, false);
            return;
          }
        }

        isFetchingMedia = false;
        postToContent({
          type: "MEDIA_ERROR",
          requestId: requestId,
          error: mediaType === "video" || mediaType === "gif"
            ? "Could not load video yet. If it hasn't downloaded in WhatsApp, click 'r3dfox' once to download it."
            : "Could not load full-resolution photo."
        });
      }
    }, 250);
  }

  // -------------------------------------------------------------------
  // 7. SELECT CHAT & SEND REPLY
  // -------------------------------------------------------------------
  function simulateClick(el) {
    if (!el) return;
    var opts = { bubbles: true, cancelable: true, view: window, button: 0 };
    try { el.dispatchEvent(new PointerEvent("pointerdown", opts)); } catch (e) {}
    try { el.dispatchEvent(new MouseEvent("mousedown", opts)); } catch (e) {}
    try { el.dispatchEvent(new PointerEvent("pointerup", opts)); } catch (e) {}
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

    var clickTarget = matchRow.querySelector('span[title]') || matchRow;
    simulateClick(clickTarget);
    simulateClick(matchRow);

    setTimeout(pushFullState, 350);
    setTimeout(pushFullState, 900);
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

  function selectAllInComposer(box) {
    box.focus();
    try {
      var range = document.createRange();
      range.selectNodeContents(box);
      var sel = window.getSelection();
      if (sel) {
        sel.removeAllRanges();
        sel.addRange(range);
      }
    } catch (e) {}
  }

  function clearComposer(box) {
    selectAllInComposer(box);
    try { document.execCommand("delete", false, null); } catch (e) {}
    try {
      box.dispatchEvent(new InputEvent("beforeinput", {
        bubbles: true,
        cancelable: true,
        inputType: "deleteContentBackward"
      }));
    } catch (e) {}
  }

  function triggerSendNow(box, insertedOk) {
    var sendBtn = findSendButton();
    if (sendBtn) {
      simulateClick(sendBtn);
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
      box.dispatchEvent(new KeyboardEvent("keypress", enterOpts));
      box.dispatchEvent(new KeyboardEvent("keyup", enterOpts));
    }

    isSendingMessage = false;
    postToContent({
      type: "SEND_RESULT",
      ok: insertedOk
    });

    setTimeout(pushFullState, 350);
    setTimeout(pushFullState, 950);
  }

  // Async one-strategy-at-a-time insertion so WhatsApp Web's Lexical editor
  // finishes its async update before we ever consider a fallback (prevents 2x-4x repeats!)
  function insertTextAsyncAndSend(box, rawText) {
    // Normalize Windows CRLF line endings so multi-line messages paste cleanly in Lexical
    var msgText = String(rawText || "").replace(/\r\n/g, "\n").replace(/\r/g, "\n");
    var expectedCompact = cleanText(msgText).replace(/\s+/g, "");

    // Clear any leftover draft text first
    if (cleanText(box.textContent).length > 0) {
      clearComposer(box);
    }

    // Helper: check if Lexical already rendered the text (works for both single-line and multi-line messages)
    function verifyOrSend(allowExecFallbackOnDupe) {
      var currentCompact = cleanText(box.textContent).replace(/\s+/g, "");
      if (currentCompact.length === 0) return false;

      // Guard against Firefox + Lexical double-paste quirk even across multi-line paragraphs
      if (allowExecFallbackOnDupe && expectedCompact.length > 0 && currentCompact.length >= expectedCompact.length * 2) {
        if (currentCompact.indexOf(expectedCompact + expectedCompact) === 0) {
          clearComposer(box);
          setTimeout(function () {
            selectAllInComposer(box);
            try { document.execCommand("insertText", false, msgText); } catch (e) {}
            setTimeout(function () {
              triggerSendNow(box, cleanText(box.textContent).length > 0);
            }, 120);
          }, 70);
          return true;
        }
      }

      triggerSendNow(box, true);
      return true;
    }

    // Strategy 1 (Primary): Single synthetic Paste event — wait 100ms for Lexical's async flush
    selectAllInComposer(box);
    try {
      var dt = new DataTransfer();
      dt.setData("text/plain", msgText);
      var pasteEvt = new ClipboardEvent("paste", {
        clipboardData: dt,
        bubbles: true,
        cancelable: true
      });
      box.dispatchEvent(pasteEvt);
    } catch (e) {}

    setTimeout(function () {
      if (verifyOrSend(true)) return;

      // Strategy 2 (Only if box is STILL completely empty after 100ms): execCommand ONLY (no extra synthetic input event)
      selectAllInComposer(box);
      try {
        document.execCommand("insertText", false, msgText);
      } catch (e) {}

      setTimeout(function () {
        if (verifyOrSend(false)) return;

        // Strategy 3 (Last resort if still empty after another 100ms): single beforeinput event
        selectAllInComposer(box);
        try {
          box.dispatchEvent(new InputEvent("beforeinput", {
            bubbles: true,
            cancelable: true,
            inputType: "insertText",
            data: msgText
          }));
        } catch (e) {}

        setTimeout(function () {
          var hasText = cleanText(box.textContent).length > 0;
          triggerSendNow(box, hasText);
        }, 100);
      }, 100);
    }, 100);
  }

  function sendTextToActiveChat(text, targetChat) {
    var msgText = String(text || "").trim();
    if (!msgText) return;

    // Prevent accidental double-triggers or overlapping sends
    var now = Date.now();
    if (isSendingMessage) return;
    if (msgText === lastSentText && (now - lastSentAt) < 1500) return;

    isSendingMessage = true;
    lastSentText = msgText;
    lastSentAt = now;

    // Safety timeout so lock can never get stuck
    setTimeout(function () { isSendingMessage = false; }, 4000);

    var doSend = function () {
      var box = findComposerBox();
      if (!box) {
        isSendingMessage = false;
        postToContent({
          type: "SEND_RESULT",
          ok: false,
          error: "Open or select a chat first before sending."
        });
        return;
      }

      insertTextAsyncAndSend(box, msgText);
    };

    var currentTitle = getActiveChatTitle();
    if (targetChat && cleanText(targetChat).toLowerCase() !== cleanText(currentTitle).toLowerCase()) {
      selectChatByTitle(targetChat);
      setTimeout(doSend, 420);
    } else {
      doSend();
    }
  }

  // -------------------------------------------------------------------
  // 8. LIVE MUTATION OBSERVER, FAST BOOT SYNC & COMMAND LISTENER
  // -------------------------------------------------------------------
  var syncTimer = null;
  function scheduleSync(delayMs) {
    if (syncTimer || isFetchingMedia) return;
    syncTimer = setTimeout(function () {
      syncTimer = null;
      if (!isFetchingMedia) {
        pushFullState();
      }
    }, delayMs || 650);
  }

  var observerAttached = false;
  function attachObserverIfReady() {
    var loggedNow = isLoggedIn();
    if (loggedNow !== wasLoggedIn) {
      wasLoggedIn = loggedNow;
      pushFullState();
    }

    if (observerAttached) return;
    var appRoot = document.querySelector("#app");
    if (!appRoot) return;
    observerAttached = true;

    var obs = new MutationObserver(function () {
      scheduleSync(750);
    });
    obs.observe(appRoot, { childList: true, subtree: true, attributes: true, attributeFilter: ["aria-label", "data-icon", "class"] });
    scheduleSync(400);
  }

  setInterval(attachObserverIfReady, 1500);

  window.addEventListener("online", function () { scheduleSync(300); });
  window.addEventListener("offline", function () { pushFullState(); });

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
    } else if (data.type === "AUTO_USE_HERE") {
      clickUseHereIfPresent();
    } else if (data.type === "SELECT_CHAT") {
      selectChatByTitle(data.title || "");
    } else if (data.type === "SEND_MESSAGE") {
      sendTextToActiveChat(data.text || "", data.chatTitle || "");
    } else if (data.type === "REQUEST_MEDIA") {
      handleRequestMedia(data.requestId || "", data.mediaId || "", data.mediaType || "photo");
    }
  });
})();