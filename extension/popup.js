(function () {
  "use strict";

  var api = typeof browser !== "undefined" ? browser : chrome;

  var statusBadge = document.getElementById("statusBadge");
  var btnMessenger = document.getElementById("btnMessenger");
  var btnHide = document.getElementById("btnHide");
  var btnOpen = document.getElementById("btnOpen");
  var btnTest = document.getElementById("btnTest");
  var btnRetry = document.getElementById("btnRetry");
  var helpBox = document.getElementById("helpBox");

  var chkCustomToast = document.getElementById("chkCustomToast");
  var chkAutoMin = document.getElementById("chkAutoMin");
  var chkSound = document.getElementById("chkSound");

  function refreshStatus() {
    api.runtime.sendMessage({ type: "GET_STATUS" }, function (resp) {
      if (api.runtime.lastError || !resp) return;

      if (resp.connected) {
        statusBadge.textContent = "Connected to Windows Tray";
        statusBadge.className = "badge ok";
        helpBox.classList.add("hidden");
        btnMessenger.disabled = false;
        btnHide.disabled = false;
        btnTest.disabled = false;
      } else {
        statusBadge.textContent = "Tray Helper Not Connected";
        statusBadge.className = "badge warn";
        helpBox.classList.remove("hidden");
        btnMessenger.disabled = true;
        btnHide.disabled = true;
        btnTest.disabled = true;
      }

      if (resp.settings) {
        chkCustomToast.checked = Boolean(resp.settings.customToast);
        chkAutoMin.checked = Boolean(resp.settings.autoMinimizeToTray);
        chkSound.checked = Boolean(resp.settings.soundEnabled);
      }
    });
  }

  function pushSettings() {
    api.runtime.sendMessage({
      type: "UPDATE_SETTINGS",
      settings: {
        customToast: chkCustomToast.checked,
        autoMinimizeToTray: chkAutoMin.checked,
        soundEnabled: chkSound.checked
      }
    });
  }

  btnMessenger.addEventListener("click", function () {
    api.runtime.sendMessage({ type: "OPEN_MINI_MESSENGER" }, function () {
      window.close();
    });
  });

  btnHide.addEventListener("click", function () {
    api.runtime.sendMessage({ type: "HIDE_TO_TRAY" }, function () {
      window.close();
    });
  });

  btnOpen.addEventListener("click", function () {
    api.runtime.sendMessage({ type: "OPEN_WHATSAPP" }, function () {
      window.close();
    });
  });

  btnTest.addEventListener("click", function () {
    api.runtime.sendMessage({ type: "TEST_TOAST" });
  });

  btnRetry.addEventListener("click", function () {
    statusBadge.textContent = "Reconnecting...";
    api.runtime.sendMessage({ type: "RECONNECT_HOST" }, function () {
      refreshStatus();
    });
  });

  chkCustomToast.addEventListener("change", pushSettings);
  chkAutoMin.addEventListener("change", pushSettings);
  chkSound.addEventListener("change", pushSettings);

  refreshStatus();
})();
