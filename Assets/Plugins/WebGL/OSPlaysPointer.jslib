mergeInto(LibraryManager.library, {
  // 1 while the browser really holds the mouse (Cursor.lockState only says what the game asked for).
  OSPlaysPointerLocked: function () { return document.pointerLockElement ? 1 : 0; },
  // The page's "click to look around" hint (Assets/WebGLTemplates/OSPlays).
  OSPlaysLookHint: function (show) { var hint = document.getElementById("look"); if (hint) hint.hidden = !show; }
});
