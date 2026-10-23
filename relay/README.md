# Servidor de salas

Para jugar a distancia, la app del anfitrión y las de sus amigos se conectan a este servidor, que solo pasa mensajes entre ellas. No guarda la partida, no ve tu Claude y no sabe nada del juego. Es un [Cloudflare Worker](https://developers.cloudflare.com/workers/) con un Durable Object por sala, y entra cómodo en el plan gratis.

Lo arma **solo el que hostea**, una sola vez. Los que se unen no hacen nada de esto.

## Cómo publicarlo (unos cinco minutos)

1. Creá una cuenta gratis en [dash.cloudflare.com/sign-up](https://dash.cloudflare.com/sign-up) y confirmá el mail. No pide tarjeta.
2. Instalá [Node.js](https://nodejs.org) (la versión LTS) si no lo tenés.
3. Bajá esta carpeta `relay` (está en el repo) y abrí una terminal adentro.
4. Iniciá sesión en Cloudflare. Se abre el navegador para que aceptes:

   ```
   npx wrangler@4 login
   ```

5. Publicá el servidor:

   ```
   npx wrangler@4 deploy
   ```

   La primera vez te pide elegir un subdominio para tus Workers (por ejemplo tu usuario). Al terminar muestra la dirección, algo como `https://dndai-relay.tu-usuario.workers.dev`.
6. Abrí esa dirección en el navegador: tiene que decir "Servidor de salas de DndAi funcionando."
7. En la app, en **Configuración** → "Jugar a distancia", pegá la dirección y guardá.

Listo. Cada vez que abras un lobby, **Crear invitación** te da el link para tus amigos.

## Si algo falla

- **"No pude conectarme con el servidor de salas"**: revisá que la dirección en Configuración sea la que mostró `wrangler deploy` y que abra en el navegador.
- **"No hay ninguna mesa abierta con ese código"**: el anfitrión tiene que tener el lobby abierto y haber tocado **Crear invitación**. Cada lobby nuevo tiene otro código.
- Para ver qué pasa en el servidor: `npx wrangler@4 tail` muestra las conexiones en vivo.
- Para probarlo en tu PC sin publicar: `npx wrangler@4 dev` y en Configuración poné `http://localhost:8787`.

## Límites

Hasta 12 conexiones por sala. El plan gratis de Workers da 100.000 pedidos por día; una mesa usa una fracción mínima, porque las conexiones quedan abiertas en vez de pedir a cada rato.
