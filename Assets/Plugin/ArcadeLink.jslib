// Pont WebSocket pour le build WebGL (System.Net.WebSockets n'existe pas en WebGL).
// Les messages reçus sont renvoyés au GameObject ArcadeLink via SendMessage.
var ArcadeLinkLib = {
  $AL: { ws: null, url: '', go: '', retry: 1000 },

  ArcadeLink_Connect: function (urlPtr, goPtr) {
    AL.url = UTF8ToString(urlPtr);
    AL.go = UTF8ToString(goPtr);

    function toUnity(method, value) {
      var send = (typeof SendMessage === 'function') ? SendMessage : Module.SendMessage;
      send(AL.go, method, value);
    }

    function schedule() {
      setTimeout(open, AL.retry);
      AL.retry = Math.min(AL.retry * 2, 15000);
    }

    function open() {
      try {
        AL.ws = new WebSocket(AL.url);
      } catch (e) {
        schedule();
        return;
      }
      AL.ws.onopen = function () { AL.retry = 1000; toUnity('OnSocketOpen', ''); };
      AL.ws.onmessage = function (e) { toUnity('OnSocketMessage', String(e.data)); };
      AL.ws.onclose = function () { toUnity('OnSocketClosed', ''); schedule(); };
    }

    open();
  },

  ArcadeLink_Send: function (msgPtr) {
    if (AL.ws && AL.ws.readyState === 1) AL.ws.send(UTF8ToString(msgPtr));
  }
};

autoAddDeps(ArcadeLinkLib, '$AL');
mergeInto(LibraryManager.library, ArcadeLinkLib);
