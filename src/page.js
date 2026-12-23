// Runs on every page before Google's own scripts, but acts only on the calendar itself.
// Sign-in pages must keep working normally.
(() => {
  if (location.host !== 'calendar.google.com') return;

  // View only: swallow everything except scrolling (wheel events are not listed).
  window.__widgetBlocked = 0;
  const block = e => { window.__widgetBlocked++; e.preventDefault(); e.stopImmediatePropagation(); };
  for (const type of ['click', 'dblclick', 'auxclick', 'contextmenu', 'mousedown', 'mouseup',
    'pointerdown', 'pointerup', 'touchstart', 'touchend', 'keydown', 'keypress', 'keyup',
    'beforeinput', 'paste', 'cut', 'drop', 'dragstart', 'dragover'])
    window.addEventListener(type, block, { capture: true, passive: false });

  // Space: hide everything that is not the calendar grid or one of its containers.
  // If Google renames things this stops matching and the full page shows instead.
  const sheet = new CSSStyleSheet();
  sheet.replaceSync(`
    body:has([role=main]) :not([role=main], [role=main] *, :has([role=main])) { display: none !important; }
    body :has([role=main]) { margin: 0 !important; padding: 0 !important; }
    [role=main] { position: fixed !important; inset: 0 !important; width: auto !important; height: auto !important;
      margin: 0 !important; border-radius: 0 !important; }
  `);
  document.adoptedStyleSheets = [...document.adoptedStyleSheets, sheet];
})();
