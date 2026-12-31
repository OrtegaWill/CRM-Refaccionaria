// RECORRIDO «EQUIPO» (IT-1075): las pantallas de entrada de una PC, que no tienen ruta (salvo «Módulo no disponible»). Preparación y
// comprobaciones del lado del servidor; el guion está en `navegador/equipo.mjs`. Se pide solo: su copia de la aplicación enciende
// `pcConParDeClaves` (como `pcs`) y su servidor abre además un punto HTTPS con un certificado inventado (`levantar({ https: true })`),
// porque el motivo «suspendida», «revocada» o «no reconocida» de `GET /syn/equipo` solo sale del certificado de cliente de la conexión
// TLS. Las PCs, sus certificados (`openssl`, en la carpeta temporal del recorrido; nunca se versionan) y sus códigos son inventados.
import { spawnSync } from 'node:child_process';
import { X509Certificate, createHash, randomInt, randomUUID } from 'node:crypto';
import { mkdirSync, readFileSync } from 'node:fs';
import { request } from 'node:https';
import { join } from 'node:path';
import { comprueba, igual, limpieza, sql, todo } from './comun.mjs';

/** Nombres inventados de las PCs del recorrido. */
export const NOMBRES = {
  mostrador: 'Recorrido equipo mostrador', // el navegador se activa con ella; se suspende y se revoca a media sesión
  deNuevo: 'Recorrido equipo de nuevo', // la misma computadora, activada otra vez tras «Borrar y activar de nuevo»
  // Sin acento: la consulta a la base del recorrido no lee bien la «é» (IT-1075, primera corrida).
  almacen: 'Recorrido equipo almacen', // tipo «almacen»: no admite Venta
  suspendida: 'Recorrido equipo suspendida', // por certificado; se reactiva, entra y se suspende a media sesión
  revocada: 'Recorrido equipo revocada', // por certificado
};
const N = NOMBRES;
/** Certificados de cliente inventados: dos de PCs autorizadas por equipo y uno que el servidor no conoce. */
const CERTIFICADOS = ['suspendida', 'revocada', 'desconocido'];

/** Movimientos esperados en la bitácora de cada PC (sin «cambio»). */
export const BITACORA_ESPERADA = {
  mostrador: 'alta,activar,suspender,reactivar,revocar',
  deNuevo: 'alta,activar',
  almacen: 'alta,activar',
  suspendida: 'alta,activar,suspender,reactivar,suspender',
  revocada: 'alta,activar,revocar',
};

/** Certificado de cliente autofirmado (P-256) en PEM: `<carpeta>/<clave>.crt` y `.key`. */
function certificadoDeCliente(carpeta, clave) {
  const r = spawnSync(
    'openssl',
    [
      'req',
      '-x509',
      '-newkey',
      'ec',
      '-pkeyopt',
      'ec_paramgen_curve:prime256v1',
      '-nodes',
      '-days',
      '30',
      '-subj',
      `/CN=Recorrido equipo ${clave}`,
      '-keyout',
      join(carpeta, `${clave}.key`),
      '-out',
      join(carpeta, `${clave}.crt`),
    ],
    { encoding: 'utf8' },
  );
  if (r.status !== 0) throw new Error('openssl falló: ' + String(r.stderr || r.error).slice(-500));
  const cert = readFileSync(join(carpeta, `${clave}.crt`));
  return {
    cert,
    key: readFileSync(join(carpeta, `${clave}.key`)),
    // La huella que guarda el servidor: SHA-256 del certificado en DER (ADR-018, decisión 1).
    huella: createHash('sha256').update(new X509Certificate(cert).raw).digest('hex'),
  };
}

/**
 * Una petición al punto HTTPS del recorrido, con certificado de cliente o sin él. El servidor es el del recorrido, con su certificado
 * inventado: por eso no se valida contra una autoridad. Sin agente compartido: cada petición es una conexión TLS nueva con su certificado.
 */
export function pedirPorTls(url, { metodo = 'GET', cuerpo, cert, key } = {}) {
  return new Promise((resolver, rechazar) => {
    const u = new URL(url);
    const datos = cuerpo === undefined ? null : JSON.stringify(cuerpo);
    const q = request(
      {
        hostname: u.hostname,
        port: u.port,
        path: u.pathname + u.search,
        method: metodo,
        headers: {
          'Content-Type': 'application/json',
          ...(metodo !== 'GET' ? { 'Idempotency-Key': randomUUID() } : {}),
          ...(datos ? { 'Content-Length': Buffer.byteLength(datos) } : {}),
        },
        ...(cert ? { cert, key } : {}),
        rejectUnauthorized: false,
        agent: false,
      },
      (r) => {
        let texto = '';
        r.setEncoding('utf8');
        r.on('data', (t) => (texto += t));
        r.on('end', () => {
          let json = null;
          try {
            json = texto ? JSON.parse(texto) : null;
          } catch {
            /* no era JSON */
          }
          resolver({ estado: r.statusCode, cuerpo: json, texto });
        });
      },
    );
    q.on('error', rechazar);
    q.setTimeout(15_000, () => q.destroy(new Error('sin respuesta')));
    if (datos) q.write(datos);
    q.end();
  });
}

const enBinario = (id) => `UUID_TO_BIN('${String(id).replace(/[^0-9a-f-]/gi, '')}')`;

export async function preparar(c, s, { carpetaNavegador, estado }) {
  if (!estado.https)
    throw new Error(
      'El servidor del recorrido no abrió su punto HTTPS (levantar({ https: true })).',
    );
  const t = s.admin;
  const registrar = (nombre, tipo) =>
    c.exigir([201], 'POST', '/syn/dispositivos', { token: t, cuerpo: { nombre, tipo } });
  const codigo = async (id) =>
    (await c.exigir([201], 'POST', `/syn/dispositivos/${id}/codigo`, { token: t })).codigo;
  const cambiar = (id, accion) =>
    c.exigir([200], 'POST', `/syn/dispositivos/${id}/${accion}`, { token: t });

  // Certificados de cliente: el guion los lee en /pw/equipo (la carpeta del navegador se monta ahí).
  const carpeta = join(carpetaNavegador, 'equipo');
  mkdirSync(carpeta, { recursive: true });
  const certs = Object.fromEntries(CERTIFICADOS.map((k) => [k, certificadoDeCliente(carpeta, k)]));

  // Dos PCs autorizadas por su certificado («Autorizar equipo», POST /syn/activacion/equipo por TLS), luego suspendida y revocada.
  const autorizarPorEquipo = async (pc, clave) => {
    const r = await pedirPorTls(`${estado.https}/api/v1/syn/activacion/equipo`, {
      metodo: 'POST',
      cuerpo: {
        codigo: await codigo(pc.id),
        descripcion: { nombre: pc.nombre, sistema: 'Linux' },
        proteccion: 'software',
      },
      cert: certs[clave].cert,
      key: certs[clave].key,
    });
    if (r.estado !== 201)
      throw new Error(`No se autorizó ${pc.nombre} por su certificado: ${r.estado} ${r.texto}`);
  };
  const suspendida = await registrar(N.suspendida, 'caja');
  await autorizarPorEquipo(suspendida, 'suspendida');
  await cambiar(suspendida.id, 'suspender');
  const revocada = await registrar(N.revocada, 'caja');
  await autorizarPorEquipo(revocada, 'revocada');
  await cambiar(revocada.id, 'revocar');

  // Las del navegador quedan pendientes: el guion las activa por pantalla con su código (vale 15 minutos y el guion corre en seguida).
  const mostrador = await registrar(N.mostrador, 'mostrador');
  const deNuevo = await registrar(N.deNuevo, 'mostrador');
  const almacen = await registrar(N.almacen, 'almacen');
  // Un código con forma pero que el servidor no emitió (las probabilidades de chocar con uno vigente son despreciables).
  const codigoRechazado = String(randomInt(10_000_000, 100_000_000));

  return {
    https: estado.https,
    nombres: N,
    ids: {
      mostrador: mostrador.id,
      deNuevo: deNuevo.id,
      almacen: almacen.id,
      suspendida: suspendida.id,
      revocada: revocada.id,
    },
    codigos: {
      mostrador: await codigo(mostrador.id),
      deNuevo: await codigo(deNuevo.id),
      almacen: await codigo(almacen.id),
      rechazado: codigoRechazado,
    },
    // Rutas dentro del contenedor del navegador.
    certificados: Object.fromEntries(
      CERTIFICADOS.map((k) => [k, { cert: `/pw/equipo/${k}.crt`, key: `/pw/equipo/${k}.key` }]),
    ),
    huellas: Object.fromEntries(CERTIFICADOS.map((k) => [k, certs[k].huella])),
    dirCertificados: carpeta, // los mismos, para las comprobaciones desde el orquestador
    // El guion suspende, reactiva y revoca «desde otra sesión»: la del administrador, en la terminal de desarrollo.
    otraSesion: { token: t, terminal: estado.tokenTerminal },
  };
}

export async function comprobar({ c, s, v, extra }) {
  const D = v.datos;
  const t = s.admin;
  for (const x of D.casos ?? []) comprueba(`Equipo · ${x.nombre}`, x.ok, x.detalle);
  igual('Equipo: casos recorridos', (D.casos ?? []).length >= 45, true);

  // Lo que el servidor contestó a cada navegador en GET /syn/equipo.
  const resp = D.equipo ?? {};
  igual(
    'Equipo: sin certificado, /syn/equipo dice sin-certificado',
    todo(resp.sinCertificado),
    todo({ autorizado: false, motivo: 'sin-certificado' }),
  );
  for (const [k, motivo] of [
    ['desconocido', 'no-reconocida'],
    ['revocada', 'revocada'],
    ['suspendida', 'suspendida'],
  ])
    igual(
      `Equipo: con el certificado «${k}», /syn/equipo dice ${motivo}`,
      todo(resp[k]),
      todo({ autorizado: false, motivo }),
    );
  igual('Equipo: reactivada, /syn/equipo la autoriza', resp.reactivada?.autorizado, true);
  igual(
    'Equipo: reactivada, /syn/equipo da su id',
    resp.reactivada?.dispositivoId,
    extra.ids.suspendida,
  );
  igual('Equipo: reactivada, /syn/equipo da su tipo', resp.reactivada?.tipo, 'caja');

  // La pantalla habló como cada PC activada: X-Dispositivo es su id.
  igual(
    'Equipo: la sesión se abrió con el id de la PC de mostrador',
    D.cabeceras?.mostrador,
    extra.ids.mostrador,
  );
  igual(
    'Equipo: tras activar de nuevo, con el id de la PC nueva',
    D.cabeceras?.deNuevo,
    extra.ids.deNuevo,
  );
  igual('Equipo: la PC de almacén habló con su id', D.cabeceras?.almacen, extra.ids.almacen);
  igual(
    'Equipo: la PC por certificado no manda X-Dispositivo',
    D.cabeceras?.suspendida ?? null,
    null,
  );

  // Cada momento del guion, según la API en ese momento (el guion lo leyó después de cada cambio).
  const momentos = D.momentos ?? [];
  const esperados = [
    ['mostrador', 'activa', 'navegador'],
    ['mostrador', 'suspendida', 'navegador'],
    ['mostrador', 'activa', 'navegador'],
    ['mostrador', 'revocada', 'navegador'],
    ['deNuevo', 'activa', 'navegador'],
    ['almacen', 'activa', 'navegador'],
    ['suspendida', 'activa', 'equipo'],
    ['suspendida', 'suspendida', 'equipo'],
  ];
  igual('Equipo: momentos leídos de /syn/dispositivos', momentos.length, esperados.length);
  esperados.forEach(([k, est, metodo], i) => {
    const m = momentos[i] ?? {};
    igual(
      `Equipo: momento ${i + 1}, «${N[k]}» ${est} (${metodo})`,
      `${m.pc}|${m.estado}|${m.metodo}`,
      `${k}|${est}|${metodo}`,
    );
  });

  // /syn/equipo por TLS ahora, desde aquí (control: el motivo depende solo del certificado y del estado de la PC en la base).
  const equipo = (opciones) => pedirPorTls(`${extra.https}/api/v1/syn/equipo`, opciones);
  const conCertificado = (k) => ({
    cert: readFileSync(join(extra.dirCertificados, `${k}.crt`)),
    key: readFileSync(join(extra.dirCertificados, `${k}.key`)),
  });
  for (const [k, motivo] of [
    ['desconocido', 'no-reconocida'],
    ['revocada', 'revocada'],
    ['suspendida', 'suspendida'],
  ])
    igual(
      `Equipo: por TLS con el certificado «${k}», al final, ${motivo}`,
      todo((await equipo(conCertificado(k))).cuerpo),
      todo({ autorizado: false, motivo }),
    );
  igual(
    'Equipo: por TLS sin certificado, sin-certificado',
    (await equipo({})).cuerpo?.motivo,
    'sin-certificado',
  );
  const porHttp = await c.llamar('GET', '/syn/equipo');
  igual('Equipo: por HTTP, sin-certificado', porHttp.cuerpo?.motivo, 'sin-certificado');

  // Estado final, por la API.
  const lista = (await c.exigir([200], 'GET', '/syn/dispositivos?pagina=1&tamano=50', { token: t }))
    .datos;
  const de = (k) => lista.find((d) => d.id === extra.ids[k]);
  for (const [k, est, metodo] of [
    ['mostrador', 'revocada', 'navegador'],
    ['deNuevo', 'activa', 'navegador'],
    ['almacen', 'activa', 'navegador'],
    ['suspendida', 'suspendida', 'equipo'],
    ['revocada', 'revocada', 'equipo'],
  ]) {
    igual(`Equipo: «${N[k]}» termina ${est}`, de(k)?.estado, est);
    igual(`Equipo: «${N[k]}» es del método ${metodo}`, de(k)?.metodo, metodo);
  }
  igual('Equipo: la de almacén es de tipo almacen', de('almacen')?.tipo, 'almacen');
  for (const k of ['suspendida', 'revocada'])
    igual(`Equipo: «${N[k]}» guarda su protección (software)`, de(k)?.proteccion, 'software');
  igual('Equipo: cinco PCs al final', lista.length, 5);

  // La base dice lo mismo que la API, y la huella es la del certificado.
  // Sin protección se escribe «sin»: la salida de `sql` pierde el último campo vacío de la última fila.
  const fila = (r) => r.join('|');
  const base = sql(
    "SELECT LOWER(BIN_TO_UUID(id)), nombre, tipo, estado, IF(huella IS NULL, 'navegador', 'equipo'), IFNULL(proteccion, 'sin') FROM syn_dispositivo",
  ).map(fila);
  igual(
    'Base: syn_dispositivo coincide con /syn/dispositivos',
    todo(base.sort()),
    todo(
      lista
        .map((d) => fila([d.id, d.nombre, d.tipo, d.estado, d.metodo, d.proteccion ?? 'sin']))
        .sort(),
    ),
  );
  for (const k of ['suspendida', 'revocada'])
    igual(
      `Base: la huella de «${N[k]}» es la de su certificado`,
      sql(
        `SELECT LOWER(HEX(huella)) FROM syn_dispositivo WHERE id = ${enBinario(extra.ids[k])}`,
      )[0]?.[0],
      extra.huellas[k],
    );
  igual(
    'Base: el certificado desconocido no es de ninguna PC',
    Number(
      sql(
        `SELECT COUNT(*) FROM syn_dispositivo WHERE huella = UNHEX('${extra.huellas.desconocido.replace(/[^0-9a-f]/g, '')}')`,
      )[0]?.[0],
    ),
    0,
  );

  // Bitácora de cada PC: la secuencia de estados que recorrió el guion.
  for (const [k, esperada] of Object.entries(BITACORA_ESPERADA)) {
    const acciones = sql(
      `SELECT accion FROM core_bitacora WHERE entidad = 'pc' AND entidad_id = ${enBinario(extra.ids[k])} ORDER BY creado_en, id`,
    )
      .map((r) => r[0])
      .filter((a) => a !== 'cambio');
    igual(`Base: bitácora de «${N[k]}»`, acciones.join(), esperada);
  }

  // Sesiones: la PC por certificado abrió una tras reactivarse; revocar cerró las de la PC de mostrador; la nueva tiene la suya.
  const sesiones = (k) =>
    sql(
      `SELECT estado, IFNULL(motivo, '') FROM core_sesion WHERE dispositivo_id = ${enBinario(extra.ids[k])} AND estado <> 'rechazada'`,
    );
  comprueba(
    'Base: la PC por certificado abrió sesión tras reactivarse',
    sesiones('suspendida').length >= 1,
    todo(sesiones('suspendida')),
  );
  const deMostrador = sesiones('mostrador');
  comprueba(
    'Base: la PC de mostrador tuvo dos sesiones y revocar cerró la última (pc_revocada)',
    deMostrador.length >= 2 && deMostrador.some(([e, m]) => e === 'cerrada' && m === 'pc_revocada'),
    todo(deMostrador),
  );
  comprueba(
    'Base: la PC activada de nuevo tiene su sesión',
    sesiones('deNuevo').length >= 1,
    todo(sesiones('deNuevo')),
  );

  // Módulos de la PC de almacén: los que dio el servidor al entrar son los de su tipo en la base, y Venta no está.
  const modulosBase = sql(
    "SELECT m.modulo FROM syn_tipo_dispositivo_modulo m JOIN syn_tipo_dispositivo t ON t.id = m.tipo_id WHERE t.codigo = 'almacen'",
  )
    .map((r) => r[0])
    .sort();
  const modulosPantalla = (D.modulosAlmacen ?? [])
    .filter((m) => m !== 'core' && m !== 'syn')
    .sort();
  igual(
    'Equipo: los módulos de la PC de almacén son los de su tipo en la base',
    todo(modulosPantalla),
    todo(modulosBase),
  );
  comprueba(
    'Equipo: el tipo almacén no admite ven',
    !modulosBase.includes('ven'),
    todo(modulosBase),
  );

  limpieza(v, 'Equipo');
}
