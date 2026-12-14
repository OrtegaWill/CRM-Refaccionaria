// Trabajador de servicio de la aplicación (IT-615; SPEC-SYN-005 §11 paso 1 y T-01, ADR-015 punto 6, ADR-012).
// Escrito a mano: sin @angular/service-worker ni dependencias. Solo guarda los archivos de la aplicación para
// que abra sin el servidor de la sucursal. Nunca toca la API, las escrituras ni otros orígenes, y no guarda
// nada en ejecución: solo lo que dice precarga.json al instalar.
//
// HUELLA la sustituye herramientas/precarga.mjs al compilar (npm run build). Con otra compilación cambia el
// texto de este archivo, el navegador ve una versión nueva y la instala aparte. Sin skipWaiting (D2): la versión
// nueva entra cuando se cierran todas las pestañas, nunca debajo de una captura abierta.
'use strict';

const HUELLA = '__HUELLA_DE_PRECARGA__';
const PREFIJO = 'aplicacion-';
const CACHE = PREFIJO + HUELLA;
/** D3: tiempo máximo de la red para abrir una página antes de usar el índice guardado (valor técnico). */
const ESPERA_NAVEGACION_MS = 5000;

const base = () => new URL('./', self.registration.scope);
const absoluta = (ruta) => new URL(ruta, base()).href;

self.addEventListener('install', (evento) => {
  evento.waitUntil(instalar());
});

/** Guarda la lista completa o nada: si un archivo falla, borra la caché a medias y la instalación falla. */
async function instalar() {
  const respuesta = await fetch(absoluta('precarga.json'), { cache: 'no-store' });
  if (!respuesta.ok) throw new Error(`precarga.json respondió ${respuesta.status}`);
  const precarga = await respuesta.json();
  if (precarga.huella !== HUELLA)
    throw new Error(
      `precarga.json es de otra compilación (${precarga.huella}, se esperaba ${HUELLA})`,
    );
  const cache = await caches.open(CACHE);
  try {
    // Primero se descargan y revisan todos; solo entonces se guardan. El servidor de la sucursal responde
    // index.html con 200 a un archivo que no existe: un text/html que no sea index.html es un archivo ausente.
    const descargados = await Promise.all(
      precarga.archivos.map(async (a) => {
        const pedido = new Request(absoluta(a), { cache: 'reload' });
        const r = await fetch(pedido);
        if (!r.ok) throw new Error(`${a} respondió ${r.status}`);
        const tipo = r.headers.get('content-type') ?? '';
        if (a !== 'index.html' && tipo.toLowerCase().includes('text/html'))
          throw new Error(`${a} respondió text/html: no existe en el servidor`);
        return [pedido, r];
      }),
    );
    for (const [pedido, r] of descargados) await cache.put(pedido, r);
  } catch (error) {
    await caches.delete(CACHE);
    throw error;
  }
}

self.addEventListener('activate', (evento) => {
  evento.waitUntil(borrarAnteriores());
});

async function borrarAnteriores() {
  const nombres = await caches.keys();
  await Promise.all(
    nombres.filter((n) => n.startsWith(PREFIJO) && n !== CACHE).map((n) => caches.delete(n)),
  );
}

/** La API se reconoce por su ruta bajo el alcance (`/api` o `/api/...`). */
function esApi(url) {
  const raiz = base().pathname;
  return url.pathname === raiz + 'api' || url.pathname.startsWith(raiz + 'api/');
}

self.addEventListener('fetch', (evento) => {
  const pedido = evento.request;
  if (pedido.method !== 'GET') return;
  const url = new URL(pedido.url);
  if (url.origin !== self.location.origin || esApi(url)) return;
  if (pedido.mode === 'navigate') {
    evento.respondWith(navegar(pedido));
    return;
  }
  // Archivos de la lista: primero la caché. Lo que no está en la caché va a la red y no se guarda.
  url.hash = '';
  evento.respondWith(
    caches
      .open(CACHE)
      .then((cache) => cache.match(url.href))
      .then((guardada) => guardada ?? fetch(pedido)),
  );
});

/** Navegación: primero la red; si falla, tarda más de 5 s o responde 5xx, el index.html guardado. */
async function navegar(pedido) {
  let reloj;
  const tope = new Promise((resolver) => {
    reloj = setTimeout(() => resolver(null), ESPERA_NAVEGACION_MS);
  });
  const red = fetch(pedido).catch(() => null);
  const respuesta = await Promise.race([red, tope]);
  clearTimeout(reloj);
  if (respuesta && respuesta.status < 500) return respuesta;
  const indice = await caches.open(CACHE).then((cache) => cache.match(absoluta('index.html')));
  if (indice) return indice;
  // Sin índice guardado: lo que diga la red, aunque tarde.
  return respuesta ?? (await red) ?? Response.error();
}
