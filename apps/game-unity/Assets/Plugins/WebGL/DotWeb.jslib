// Browser side of Scripts/Game/Net/WebPage.cs (web build only: the game served at /play/).
mergeInto(LibraryManager.library, {
  // the page's address, e.g. https://dotboard-api.onrender.com/play/#t=... (absoluteURL can lag behind the hash)
  DotWeb_Href: function () {
    var s = String(window.location.href);
    var n = lengthBytesUTF8(s) + 1, p = _malloc(n);
    stringToUTF8(s, p, n);
    return p;
  },
  // drops the "#t=<staff token>" from the address bar so it is not bookmarked or shared
  DotWeb_ClearHash: function () {
    try { history.replaceState(null, '', window.location.pathname + window.location.search); } catch (e) {}
  },
  // same tab (Safari blocks pop-ups that a tap did not open directly)
  DotWeb_Go: function (url) {
    window.location.href = UTF8ToString(url);
  },
  DotWeb_IsIOS: function () {
    var ua = navigator.userAgent || '';
    return (/iPad|iPhone|iPod/.test(ua) || (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1)) ? 1 : 0;
  },
  // share of the game's canvas hidden by the phone keyboard (0..1): Chrome's VirtualKeyboard API when it
  // reports a size, else the visual viewport (shrinks above the keyboard in Chrome, Firefox and Safari)
  DotWeb_KeyboardShare: function () {
    var c = document.getElementById('game');
    if (!c) return 0;
    var r = c.getBoundingClientRect();
    if (r.height <= 0) return 0;
    var hidden = 0, vk = navigator.virtualKeyboard;
    if (vk && vk.boundingRect && vk.boundingRect.height > 0) hidden = r.bottom - vk.boundingRect.top;
    else if (window.visualViewport) hidden = r.bottom - (visualViewport.offsetTop + visualViewport.height);
    return hidden > 40 ? Math.min(0.7, hidden / r.height) : 0;
  },
  // let go of Unity's hidden typing box so the phone keyboard closes and stays closed
  DotWeb_BlurInput: function () {
    var a = document.activeElement;
    if (a && (a.tagName === 'INPUT' || a.tagName === 'TEXTAREA')) a.blur();
  },
  // the loading screen stays up until the game draws its first screen
  DotWeb_Ready: function () {
    if (typeof window.dotboardReady === 'function') window.dotboardReady();
  },
});
