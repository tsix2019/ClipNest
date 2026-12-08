// Picks Chinese or English: ?lang= in the URL, then the saved choice, then the browser language.
(function () {
  var html = document.documentElement;
  var fromUrl = new URLSearchParams(location.search).get("lang");
  var saved = null;
  try { saved = localStorage.getItem("clipnest-lang"); } catch (e) { }
  var lang = fromUrl || saved || ((navigator.language || "").toLowerCase().indexOf("zh") === 0 ? "zh" : "en");
  if (lang !== "zh" && lang !== "en") lang = "en";

  function apply(l) {
    html.setAttribute("data-lang", l);
    html.setAttribute("lang", l === "zh" ? "zh-CN" : "en");
    var title = document.querySelector("title[data-" + l + "]");
    if (title) document.title = title.getAttribute("data-" + l);
  }
  apply(lang);

  window.toggleLang = function () {
    lang = lang === "zh" ? "en" : "zh";
    try { localStorage.setItem("clipnest-lang", lang); } catch (e) { }
    apply(lang);
  };
})();
