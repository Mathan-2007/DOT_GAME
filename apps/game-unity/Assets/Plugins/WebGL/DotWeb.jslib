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
  // the loading screen stays up until the game draws its first screen
  DotWeb_Ready: function () {
    if (typeof window.dotboardReady === 'function') window.dotboardReady();
  },
});
