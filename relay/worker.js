// The room server for DndAi's online lobby, a Cloudflare Worker with one Durable Object per room.
//
// It knows nothing about the game. The host's app connects to /room/CODE as the host and every player's app connects to the
// same room as a player. The server passes text frames between them: a player's frame reaches the host wrapped as
// {"from": id, "data": ...}, and the host answers with {"to": id, "data": ...}. Joining, the code check, sheets and the DM all
// live in the host's app.
//
// Uses the WebSocket Hibernation API, so an idle room costs nothing.

const CODE = /^[A-Z0-9]{4,12}$/;
// What one frame may carry: the host sends whole views of the table, a player only short requests.
const MAX_HOST_FRAME = 1000 * 1000;
const MAX_PLAYER_FRAME = 32 * 1024;
const MAX_PLAYERS = 12;

export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    const parts = url.pathname.split("/").filter(Boolean);
    if (parts.length === 0)
      return text("Servidor de salas de DndAi funcionando.");
    if (parts.length === 2 && parts[0] === "r")
      return invite(parts[1].toUpperCase(), url);
    if (parts.length === 2 && parts[0] === "room") {
      const code = parts[1].toUpperCase();
      if (!CODE.test(code))
        return text("Código de sala inválido.", 400);
      if (request.headers.get("Upgrade") !== "websocket")
        return text("Se esperaba un WebSocket.", 426);
      const room = env.ROOMS.get(env.ROOMS.idFromName(code));
      return room.fetch(request);
    }
    return text("No existe.", 404);
  },
};

export class Room {
  constructor(state) {
    this.state = state;
  }

  async fetch(request) {
    const url = new URL(request.url);
    const role = url.searchParams.get("role");
    const pair = new WebSocketPair();
    const [client, server] = Object.values(pair);

    if (role === "host") {
      // The first host to arrive claims the room with a secret; only that secret can host it again (after a reconnect).
      const secret = url.searchParams.get("secret") || "";
      if (secret.length < 16)
        return refuse(pair, "Falta el secreto del anfitrión.");
      const hash = await sha256(secret);
      const owner = await this.state.storage.get("owner");
      if (owner && owner !== hash)
        return refuse(pair, "Ese código ya lo usa otra mesa. Cerrá el lobby y abrilo de nuevo para tener otro código.");
      if (!owner)
        await this.state.storage.put("owner", hash);
      for (const old of this.state.getWebSockets("host"))
        old.close(4000, "Otro inicio del anfitrión");
      this.state.acceptWebSocket(server, ["host", "conn:" + crypto.randomUUID().slice(0, 8)]);
      server.send(JSON.stringify({ event: "ready" }));
      for (const player of this.state.getWebSockets("player"))
        server.send(JSON.stringify({ event: "open", conn: this.connOf(player) }));
      return new Response(null, { status: 101, webSocket: client });
    }

    if (role === "player") {
      if (this.state.getWebSockets("host").length === 0)
        return refuse(pair, "No hay ninguna mesa abierta con ese código. Fijate el código o pedile al anfitrión que abra el lobby.");
      if (this.state.getWebSockets("player").length >= MAX_PLAYERS)
        return refuse(pair, "La mesa está llena.");
      const conn = crypto.randomUUID().slice(0, 8);
      this.state.acceptWebSocket(server, ["player", "conn:" + conn]);
      server.send(JSON.stringify({ event: "ready" }));
      this.toHost({ event: "open", conn });
      return new Response(null, { status: 101, webSocket: client });
    }

    return refuse(pair, "Falta role=host o role=player.");
  }

  async webSocketMessage(ws, message) {
    if (typeof message !== "string")
      return;
    if (this.state.getTags(ws).includes("host")) {
      if (message.length > MAX_HOST_FRAME)
        return;
      let frame;
      try { frame = JSON.parse(message); } catch { return; }
      if (typeof frame.close === "string") {
        for (const player of this.player(frame.close))
          player.close(4001, "El anfitrión cerró la conexión");
        return;
      }
      if (typeof frame.data !== "string")
        return;
      if (frame.to === "*") {
        for (const player of this.state.getWebSockets("player"))
          player.send(frame.data);
      } else if (typeof frame.to === "string") {
        for (const player of this.player(frame.to))
          player.send(frame.data);
      }
      return;
    }
    if (message.length <= MAX_PLAYER_FRAME)
      this.toHost({ from: this.connOf(ws), data: message });
  }

  async webSocketClose(ws, code) {
    const tags = this.state.getTags(ws);
    if (tags.includes("host")) {
      // A host replaced by its own reconnect keeps the players. Otherwise they are told the host left.
      const self = this.connOf(ws);
      if (this.state.getWebSockets("host").some(other => this.connOf(other) !== self))
        return;
      for (const player of this.state.getWebSockets("player"))
        player.close(4002, "El anfitrión se desconectó");
    } else {
      this.toHost({ event: "close", conn: this.connOf(ws) });
    }
    try { ws.close(code === 1005 ? 1000 : code, "chau"); } catch { }
  }

  async webSocketError(ws) {
    await this.webSocketClose(ws, 1011);
  }

  toHost(frame) {
    for (const host of this.state.getWebSockets("host"))
      host.send(JSON.stringify(frame));
  }

  player(conn) {
    return this.state.getWebSockets("conn:" + conn).filter(ws => this.state.getTags(ws).includes("player"));
  }

  connOf(ws) {
    const tag = this.state.getTags(ws).find(t => t.startsWith("conn:"));
    return tag ? tag.slice(5) : "";
  }
}

function invite(code, url) {
  const safe = CODE.test(code) ? code : "";
  const body = `<!doctype html><html lang="es"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Partida de D&amp;D</title><body style="font-family:system-ui;max-width:520px;margin:40px auto;padding:0 16px;background:#17130f;color:#efe4d2">
<h1>Te invitaron a una partida</h1><p>Abrí la app <b>D&amp;D con Claude</b>, tocá <b>Unirse a una partida</b> y pegá este link:</p>
<p style="background:#2b231b;padding:12px;border-radius:6px;word-break:break-all">${url.origin}/r/${safe}</p></body></html>`;
  return new Response(body, { headers: { "Content-Type": "text/html; charset=utf-8", "Content-Security-Policy": "default-src 'none'; style-src 'unsafe-inline'" } });
}

// Errors go over the socket, because a WebSocket client never sees the body of a refused upgrade.
function refuse(pair, message) {
  const [client, server] = Object.values(pair);
  server.accept();
  server.send(JSON.stringify({ error: message }));
  server.close(4004, "refused");
  return new Response(null, { status: 101, webSocket: client });
}

function text(body, status = 200) {
  return new Response(body, { status, headers: { "Content-Type": "text/plain; charset=utf-8" } });
}

async function sha256(value) {
  const digest = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(value));
  return [...new Uint8Array(digest)].map(b => b.toString(16).padStart(2, "0")).join("");
}
