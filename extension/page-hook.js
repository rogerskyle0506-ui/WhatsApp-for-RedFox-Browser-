(function () {
  "use strict";

  if (window.__WA_TRAY_HOOKED__) return;
  window.__WA_TRAY_HOOKED__ = true;

  // Config updated dynamically by content.js
  var cfg = {
    useCustomToast: true
  };

  window.addEventListener("message", function (event) {
    if (event.source !== window) return;
    var data = event.data;
    if (!data || data.source !== "WA_TRAY_CONFIG") return;
    if (typeof data.useCustomToast === "boolean") {
      cfg.useCustomToast = data.useCustomToast;
    }
  });

  function relayNotification(title, options) {
    try {
      var opts = options || {};
      window.postMessage(
        {
          source: "WA_TRAY_BRIDGE",
          type: "NOTIFICATION",
          title: String(title || "WhatsApp"),
          body: String(opts.body || ""),
          tag: String(opts.tag || "")
        },
        "https://web.whatsapp.com"
      );
    } catch (e) {
      // Ignore bridge errors
    }
  }

  // 1. Hook standard window.Notification
  var OrigNotification = window.Notification;
  if (typeof OrigNotification === "function") {
    function WrappedNotification(title, options) {
      relayNotification(title, options);

      // If our Windows 7 custom toast is active, suppress the duplicate browser popup
      // and return a safe dummy Notification object so WhatsApp Web scripts stay happy.
      if (cfg.useCustomToast) {
        var dummy = {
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
        return dummy;
      }

      return new OrigNotification(title, options);
    }

    // Preserve static properties & methods
    Object.defineProperty(WrappedNotification, "permission", {
      get: function () {
        return OrigNotification.permission;
      },
      configurable: true
    });

    if ("maxActions" in OrigNotification) {
      Object.defineProperty(WrappedNotification, "maxActions", {
        get: function () {
          return OrigNotification.maxActions;
        },
        configurable: true
      });
    }

    WrappedNotification.requestPermission = function (cb) {
      return OrigNotification.requestPermission(cb);
    };

    WrappedNotification.prototype = OrigNotification.prototype;
    window.Notification = WrappedNotification;
  }

  // 2. Also hook ServiceWorkerRegistration.prototype.showNotification (fallback)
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
})();
