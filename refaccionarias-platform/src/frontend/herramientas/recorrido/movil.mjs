// RECORRIDO «MOVIL» (IT-1128): capturas de `/autorizar-equipo` en iPhone, Android y tableta para la guía de móviles (IT-856).
// Preparación y comprobaciones del lado del servidor; el guion y la función de captura están en `navegador/movil.mjs`. Se pide
// solo: su copia de la aplicación enciende `pcConParDeClaves` (sin ella no existe la pantalla). Aquí además se compila una
// SEGUNDA copia con la bandera apagada (pantalla 6), servida por un servidor mínimo que pasa `/api` al servidor del recorrido.
// Los equipos, sus códigos y las contraseñas de sus certificados son de la prueba y mueren con el entorno.
import { createReadStream, existsSync, statSync } from 'node:fs';
import { createServer, request } from 'node:http';
import { extname, join, normalize, sep } from 'node:path';
import { banderasDelRecorrido } from './banderas-recorrido.mjs';
import { comprueba, igual, limpieza, sql, todo } from './comun.mjs';
import { capturasEsperadas, PERFILES } from './navegador/movil.mjs';
import { prepararWeb } from './preparar-web.mjs';

/** El equipo que se registra por perfil: un teléfono para iPhone y Android, una tableta para la tableta. */
export const EQUIPOS = {
  iphone: { nombre: 'Recorrido teléfono iPhone', tipo: 'movil' },
  android: { nombre: 'Recorrido teléfono Android', tipo: 'movil' },
  tableta: { nombre: 'Recorrido tableta', tipo: 'tableta' },
};

/**
 * El código equivocado de la pantalla 2. Tres intentos fallidos desde el mismo origen (uno por perfil): por debajo de los cinco
 * que ponen la espera de 15 minutos (IT-854), que también rechazaría los códigos buenos.
 */
export const CODIGO_EQUIVOCADO = '13572468';

const TIPOS = {
  '.html': 'text/html; charset=utf-8',
  '.js': 'text/javascript; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.json': 'application/json',
  '.svg': 'image/svg+xml',
  '.png': 'image/png',
  '.ico': 'image/x-icon',
  '.woff2': 'font/woff2',
  '.webmanifest': 'application/manifest+json',
  '.txt': 'text/plain; charset=utf-8',
};

/**
 * Sirve la copia con la bandera apagada en un puerto libre de 127.0.0.1 (el contenedor del navegador usa la red del anfitrión).
 * `/api/...` pasa tal cual al servidor del recorrido; lo que no es un archivo recibe `index.html`, como lo hace el servidor real.
 * `unref`: si el recorrido falla antes de `comprobar`, no deja vivo al orquestador.
 */
export function servirCopia(raiz, api) {
  const destino = new URL(api);
  const servidor = createServer((pet, res) => {
    if (pet.url.startsWith('/api/')) {
      const reenvio = request(
        {
          host: destino.hostname,
          port: destino.port,
          method: pet.method,
          path: pet.url,
          headers: pet.headers,
        },
        (r) => {
          res.writeHead(r.statusCode ?? 502, r.headers);
          r.pipe(res);
        },
      );
      reenvio.on('error', () => {
        res.writeHead(502);
        res.end();
      });
      pet.pipe(reenvio);
      return;
    }
    const ruta = decodeURIComponent(new URL(pet.url, 'http://127.0.0.1').pathname);
    let archivo = normalize(join(raiz, ruta));
    const dentro = archivo === raiz || archivo.startsWith(raiz + sep);
    // Como el servidor real (ServidorWeb.cs): todo GET fuera de `/api` que no es un archivo recibe `index.html`, también
    // `banderas.json`, que no existe en la copia (la aplicación lo lee como inválido y usa las banderas compiladas).
    if (!dentro || !existsSync(archivo) || statSync(archivo).isDirectory())
      archivo = join(raiz, 'index.html');
    res.writeHead(200, {
      'Content-Type': TIPOS[extname(archivo)] ?? 'application/octet-stream',
      'Cache-Control': 'no-store',
    });
    createReadStream(archivo).pipe(res);
  });
  return new Promise((resolver, rechazar) => {
    servidor.on('error', rechazar);
    servidor.listen(0, '127.0.0.1', () => {
      servidor.unref();
      resolver(servidor);
    });
  });
}

let copia = null;

export async function preparar(c, s, { estado }) {
  // 1. La segunda copia, con las mismas banderas que la del recorrido salvo `pcConParDeClaves` (IT-1072). Va primero: tarda unos
  //    minutos y los códigos valen 15.
  console.log('Compilando la segunda copia (pcConParDeClaves apagada)…');
  const web = prepararWeb({
    destino: join(estado.carpeta, 'web-sin-bandera'),
    tokenTerminal: estado.tokenTerminal,
    ...banderasDelRecorrido(['movil']),
    pcConParDeClaves: false,
  });
  copia = await servirCopia(web, estado.api);
  const baseSinBandera = `http://127.0.0.1:${copia.address().port}`;

  // 2. Un equipo pendiente por perfil y su código de un solo uso, como en Administración > PCs.
  const t = s.admin;
  const ids = {};
  const codigos = {};
  for (const perfil of Object.keys(PERFILES)) {
    const { nombre, tipo } = EQUIPOS[perfil];
    const equipo = await c.exigir([201], 'POST', '/syn/dispositivos', {
      token: t,
      cuerpo: { nombre, tipo },
    });
    ids[perfil] = equipo.id;
    let codigo;
    // El equivocado nunca puede ser uno de los buenos (una vez en cien millones): se pide otro.
    do
      codigo = (
        await c.exigir([201], 'POST', `/syn/dispositivos/${equipo.id}/codigo`, { token: t })
      ).codigo;
    while (codigo === CODIGO_EQUIVOCADO);
    codigos[perfil] = codigo;
  }
  return { ids, codigos, codigoEquivocado: CODIGO_EQUIVOCADO, baseSinBandera };
}

const enBinario = (id) => `UUID_TO_BIN('${String(id).replace(/[^0-9a-f-]/gi, '')}')`;

export async function comprobar({ c, s, v, extra }) {
  try {
    const D = v.datos ?? {};
    for (const x of D.casos ?? []) comprueba(`Móvil · ${x.nombre}`, x.ok, x.detalle);

    // Las capturas: exactamente las esperadas, en orden, y ninguna vacía.
    igual('Móvil: capturas tomadas', todo(D.capturas), todo(capturasEsperadas()));
    const vacias = (D.archivos ?? []).filter((a) => !(a.bytes > 0)).map((a) => a.nombre);
    comprueba('Móvil: ninguna captura vacía', vacias.length === 0, todo(vacias));
    igual('Móvil: el guion nunca pidió la descarga (sirve una vez)', D.descargasPedidas, 0);

    // Cada equipo quedó autorizado con su certificado de archivo, y su código usado.
    const lista = (
      await c.exigir([200], 'GET', '/syn/dispositivos?pagina=1&tamano=50', { token: s.admin })
    ).datos;
    for (const [perfil, id] of Object.entries(extra.ids)) {
      const d = lista.find((x) => x.id === id);
      igual(`Móvil: el equipo de ${perfil} quedó activo`, d?.estado, 'activa');
      igual(
        `Móvil: el equipo de ${perfil} es de tipo ${EQUIPOS[perfil].tipo}`,
        d?.tipo,
        EQUIPOS[perfil].tipo,
      );
      const fila = sql(
        `SELECT proteccion, huella IS NOT NULL FROM syn_dispositivo WHERE id = ${enBinario(id)}`,
      )[0];
      igual(`Base: el equipo de ${perfil} tiene protección «archivo»`, fila?.[0], 'archivo');
      igual(`Base: el equipo de ${perfil} guardó su huella`, fila?.[1], '1');
      igual(
        `Base: el código de ${perfil} quedó usado`,
        sql(
          `SELECT COUNT(*) FROM syn_codigo_activacion WHERE pc_id = ${enBinario(id)} AND usado_en IS NOT NULL`,
        )[0]?.[0],
        '1',
      );
    }
    limpieza(v, 'Móvil');
  } finally {
    copia?.closeAllConnections();
    copia?.close();
    copia = null;
  }
}
