// RECORRIDO «PCS» (IT-1072): Administración > PCs de punta a punta. Preparación y comprobaciones del lado del servidor; el guion está
// en `navegador/pcs.mjs`. Se pide solo: su copia de la aplicación enciende `pcConParDeClaves` (sin ella no existe la pantalla) y con
// ella el navegador se activa como PC antes de entrar. Las PCs, sus claves y sus códigos son inventados y mueren con el entorno.
import { generateKeyPairSync, sign } from 'node:crypto';
import { ClienteApi } from './cliente-api.mjs';
import { usuarioConRol } from './sembrar.mjs';
import { comprueba, igual, limpieza, sql, todo } from './comun.mjs';

/** Nombres inventados de las PCs del recorrido. */
export const NOMBRES = {
  propia: 'Recorrido PC propia', // el navegador del recorrido se activa con ella
  activa: 'Recorrido PC caja', // con caja; se suspende, se reactiva, se revoca y se autoriza de nuevo por pantalla
  pendiente: 'Recorrido PC pendiente',
  suspendida: 'Recorrido PC suspendida',
  revocada: 'Recorrido PC revocada',
  nueva: 'Recorrido PC nueva', // se registra por pantalla
};
const N = NOMBRES;

/** Lo que cada filtro debe dejar en la lista, en el orden del guion (paso C). */
export const FILTROS_ESPERADOS = [
  ['Estado de la PC', 'Pendientes', 'pendiente', null, [N.pendiente]],
  ['Estado de la PC', 'Activas', 'activa', null, [N.activa, N.propia]],
  ['Estado de la PC', 'Suspendidas', 'suspendida', null, [N.suspendida]],
  ['Estado de la PC', 'Revocadas', 'revocada', null, [N.revocada]],
  ['Estado de la PC', 'Todos los estados', null, null, Object.values(N).slice(0, 5)],
  ['Tipo de PC', 'Caja', null, 'caja', [N.activa]],
  ['Tipo de PC', 'Mostrador', null, 'mostrador', [N.pendiente, N.revocada]],
  ['Tipo de PC', 'Todos los tipos', null, null, Object.values(N).slice(0, 5)],
  ['Estado de la PC', 'Suspendidas', 'suspendida', null, [N.suspendida]],
  ['Tipo de PC', 'Caja', 'suspendida', 'caja', []],
];

/** Par de claves EC P-256 como el que genera el navegador al activarse; la clave pública va en JWK. */
export function parDeClaves() {
  const { publicKey, privateKey } = generateKeyPairSync('ec', { namedCurve: 'prime256v1' });
  const { kty, crv, x, y } = publicKey.export({ format: 'jwk' });
  return { publica: { kty, crv, x, y }, privada: privateKey };
}

/** Firma P1363 en base64url, como `firmarDesafio` de la aplicación. */
export const firmar = (privada, texto) =>
  sign('sha256', Buffer.from(texto), { key: privada, dsaEncoding: 'ieee-p1363' }).toString(
    'base64url',
  );

/** `POST /syn/activacion` con un código y una clave pública: lo que hace «Activar esta computadora». */
export const activarConCodigo = (c, codigo, publica, nombre = 'PC del recorrido') =>
  c.llamar('POST', '/syn/activacion', {
    cuerpo: {
      codigo,
      clavePublica: publica,
      descripcion: { nombre, navegador: 'Recorrido', sistema: 'Node' },
    },
  });

/** Sesión abierta DESDE una PC activada (prueba de posesión): `X-Dispositivo` es su id. */
async function sesionDesdeLaPc(api, pcId, privada, acceso, contrasena) {
  const pc = new ClienteApi(api, pcId);
  const d = await pc.exigir([200], 'POST', '/syn/desafios', { cuerpo: { dispositivoId: pcId } });
  const r = await pc.exigir([200], 'POST', '/core/sesiones', {
    cuerpo: {
      nombreAcceso: acceso,
      contrasena,
      dispositivo: { id: pcId, desafio: d.desafio, firma: firmar(privada, d.desafio) },
    },
  });
  return { pc, token: r.tokens.tokenAcceso };
}

const enBinario = (id) => `UUID_TO_BIN('${String(id).replace(/[^0-9a-f-]/gi, '')}')`;

export async function preparar(c, s, { estado }) {
  const t = s.admin;
  const registrar = (nombre, tipo) =>
    c.exigir([201], 'POST', '/syn/dispositivos', { token: t, cuerpo: { nombre, tipo } });
  const codigo = async (id) =>
    (await c.exigir([201], 'POST', `/syn/dispositivos/${id}/codigo`, { token: t })).codigo;
  const activar = async (pc) => {
    const par = parDeClaves();
    const r = await activarConCodigo(c, await codigo(pc.id), par.publica, pc.nombre);
    if (r.estado !== 201) throw new Error(`No se activó ${pc.nombre}: ${r.estado} ${r.texto}`);
    return par;
  };
  const cambiar = (pc, accion) =>
    c.exigir([200], 'POST', `/syn/dispositivos/${pc.id}/${accion}`, { token: t });

  const propia = await registrar(N.propia, 'administracion');
  const activa = await registrar(N.activa, 'caja');
  const parActiva = await activar(activa);
  const caja = await c.exigir([201], 'POST', '/pos/cajas', {
    token: t,
    cuerpo: { clave: 'PC1', nombre: 'Caja de la PC del recorrido', dispositivoId: activa.id },
  });
  const pendiente = await registrar(N.pendiente, 'mostrador');
  const suspendida = await registrar(N.suspendida, 'almacen');
  await activar(suspendida);
  await cambiar(suspendida, 'suspender');
  const revocada = await registrar(N.revocada, 'mostrador');
  await activar(revocada);
  await cambiar(revocada, 'revocar');

  // Nadie suspende ni revoca la PC desde la que opera (DEC-091, DEC-094): con una sesión abierta desde «caja», la API lo rechaza.
  // La sesión queda abierta: al revocar la PC por pantalla debe cerrarse.
  const desdeCaja = await sesionDesdeLaPc(
    estado.api,
    activa.id,
    parActiva.privada,
    'admin',
    s.claveAdmin,
  );
  const intento = async (accion) => {
    const r = await desdeCaja.pc.llamar('POST', `/syn/dispositivos/${activa.id}/${accion}`, {
      token: desdeCaja.token,
    });
    return { estado: r.estado, codigo: r.cuerpo?.codigo ?? null };
  };
  const propia422 = { suspender: await intento('suspender'), revocar: await intento('revocar') };
  const antes = (
    await desdeCaja.pc.llamar('GET', '/syn/dispositivos?pagina=1&tamano=5', {
      token: desdeCaja.token,
    })
  ).estado;

  const sinBitacora = await usuarioConRol(
    c,
    t,
    s.empresaId,
    'pcsinbit',
    'Prueba PCs sin bitácora',
    ['syn.dispositivo.administrar'],
  );
  return {
    nombres: N,
    codigoPropia: await codigo(propia.id), // vale 15 minutos: el guion corre en seguida
    ids: {
      propia: propia.id,
      activa: activa.id,
      pendiente: pendiente.id,
      suspendida: suspendida.id,
      revocada: revocada.id,
    },
    cajaId: caja.id,
    propia422,
    sesionDeCaja: { token: desdeCaja.token, antes },
    sinBitacora,
  };
}

export async function comprobar({ c, s, v, extra, estado }) {
  const D = v.datos;
  const t = s.admin;
  for (const x of D.casos ?? []) comprueba(`PCs · ${x.nombre}`, x.ok, x.detalle);
  igual('PCs: casos recorridos', (D.casos ?? []).length >= 40, true);

  // La pantalla habla como la PC activada, no como la terminal de desarrollo.
  igual(
    'PCs: la lista se pidió con el id de la PC propia en X-Dispositivo',
    D.cabeceraDispositivo,
    extra.ids.propia,
  );

  // Filtros: lo mostrado = lo que respondió la API en ese momento = lo esperado; y lo que se pidió.
  const filtros = D.filtros ?? [];
  igual('PCs: filtros recorridos', filtros.length, FILTROS_ESPERADOS.length);
  FILTROS_ESPERADOS.forEach(([etiqueta, opcion, est, tipo, nombres], i) => {
    const f = filtros[i] ?? {};
    const e = `PCs: filtro ${i + 1} «${etiqueta}» = «${opcion}»`;
    igual(`${e}, la pantalla muestra lo que respondió la API`, todo(f.pantalla), todo(f.api));
    igual(`${e}, lista esperada`, todo(f.pantalla), todo([...nombres].sort()));
    igual(`${e}, se pidió estado=${est ?? '(ninguno)'}`, f.estado, est);
    igual(`${e}, se pidió tipo=${tipo ?? '(ninguno)'}`, f.tipo, tipo);
    igual(`${e}, el combo muestra la opción`, f.mostrado, opcion);
  });
  const quitar = D.trasQuitarFiltros ?? {};
  igual(
    'PCs: «Quitar filtros» deja el estado en «Todos los estados»',
    quitar.estado,
    'Todos los estados',
  );
  igual('PCs: «Quitar filtros» deja el tipo en «Todos los tipos»', quitar.tipo, 'Todos los tipos');
  igual(
    'PCs: «Quitar filtros» vuelve a la lista inicial',
    todo(quitar.pantalla),
    todo(Object.values(N).slice(0, 5).sort()),
  );

  // La PC propia, por la API (la pantalla oculta los botones; el servidor además lo rechaza).
  for (const accion of ['suspender', 'revocar']) {
    igual(
      `PCs: ${accion} la PC de la propia sesión responde 422`,
      extra.propia422[accion].estado,
      422,
    );
    igual(
      `PCs: ${accion} la PC propia, con el código del contrato`,
      extra.propia422[accion].codigo,
      'syn.dispositivo.es_el_de_la_sesion',
    );
  }

  // Estado final, por la API.
  const lista = (await c.exigir([200], 'GET', '/syn/dispositivos?pagina=1&tamano=50', { token: t }))
    .datos;
  const de = (nombre, est) =>
    lista.filter((d) => d.nombre === nombre && (!est || d.estado === est));
  const caja = lista.find((d) => d.id === extra.ids.activa);
  igual('PCs: la PC con caja quedó revocada', caja?.estado, 'revocada');
  igual('PCs: autorizar de nuevo conserva el nombre', caja?.nombre, N.activa);
  igual('PCs: autorizar de nuevo conserva el tipo', caja?.tipo, 'caja');
  comprueba(
    'PCs: la revocada tiene código vigente (autorizar de nuevo)',
    Boolean(caja?.codigoVenceEn),
    todo(caja),
  );
  igual('PCs: la otra PC con el mismo nombre está pendiente', de(N.activa, 'pendiente').length, 1);
  igual(
    'PCs: la PC propia sigue activa',
    lista.find((d) => d.id === extra.ids.propia)?.estado,
    'activa',
  );
  igual(
    'PCs: la PC propia es del método del navegador',
    lista.find((d) => d.id === extra.ids.propia)?.metodo,
    'navegador',
  );
  for (const k of ['pendiente', 'suspendida', 'revocada'])
    igual(`PCs: «${N[k]}» no cambió`, lista.find((d) => d.id === extra.ids[k])?.estado, k);
  const nueva = de(N.nueva)[0];
  igual('PCs: la PC registrada por pantalla está pendiente', nueva?.estado, 'pendiente');
  igual('PCs: la PC registrada por pantalla es de tipo mostrador', nueva?.tipo, 'mostrador');
  comprueba(
    'PCs: tras anular, la registrada no tiene código vigente',
    nueva && !nueva.codigoVenceEn,
    todo(nueva),
  );

  // El código anulado ya no activa; uno nuevo sí (control: el rechazo es por la anulación, no por la clave ni el entorno).
  comprueba('PCs: el guion leyó el código anulado', /^\d{8}$/.test(D.codigoNueva ?? ''));
  const anulado = await activarConCodigo(c, D.codigoNueva ?? '00000000', parDeClaves().publica);
  igual('PCs: el código anulado ya no activa (422)', anulado.estado, 422);
  if (nueva) {
    const otro = await c.exigir([201], 'POST', `/syn/dispositivos/${nueva.id}/codigo`, {
      token: t,
    });
    const bien = await activarConCodigo(c, otro.codigo, parDeClaves().publica, N.nueva);
    igual('PCs: un código nuevo sí activa (201)', bien.estado, 201);
    const leida = await c.exigir([200], 'GET', `/syn/dispositivos/${nueva.id}`, { token: t });
    igual('PCs: activada con el código nuevo, la API la da activa', leida.estado, 'activa');
    const codigos = sql(
      `SELECT SUM(usado_en IS NULL AND vence_en <= UTC_TIMESTAMP(3)), SUM(usado_en IS NOT NULL) FROM syn_codigo_activacion WHERE pc_id = ${enBinario(nueva.id)}`,
    )[0];
    igual(
      'Base: la registrada tiene un código anulado (vencido sin usar)',
      Number(codigos?.[0]),
      1,
    );
    igual('Base: la registrada tiene un código usado', Number(codigos?.[1]), 1);
    comprueba(
      'Base: la anulación quedó en la bitácora de la PC',
      sql(
        `SELECT accion FROM core_bitacora WHERE entidad = 'pc' AND entidad_id = ${enBinario(nueva.id)}`,
      )
        .map((r) => r[0])
        .includes('anular_codigo'),
    );
  }

  // La base dice lo mismo que la API.
  const despues = (
    await c.exigir([200], 'GET', '/syn/dispositivos?pagina=1&tamano=50', { token: t })
  ).datos;
  const fila = (r) => r.join('|');
  const base = sql('SELECT LOWER(BIN_TO_UUID(id)), nombre, tipo, estado FROM syn_dispositivo').map(
    fila,
  );
  igual(
    'Base: syn_dispositivo coincide con /syn/dispositivos',
    todo(base.sort()),
    todo(despues.map((d) => fila([d.id, d.nombre, d.tipo, d.estado])).sort()),
  );
  igual('PCs: siete PCs al final', despues.length, 7);

  // Revocar cerró las sesiones de la PC, y su token ya no sirve.
  const sesiones = sql(
    `SELECT estado, IFNULL(motivo, '') FROM core_sesion WHERE dispositivo_id = ${enBinario(extra.ids.activa)} AND estado <> 'rechazada'`,
  );
  comprueba('Base: la PC con caja tuvo su sesión', sesiones.length >= 1, todo(sesiones));
  comprueba(
    'Base: revocar cerró sus sesiones (cerrada, pc_revocada)',
    sesiones.length >= 1 && sesiones.every(([e, m]) => e === 'cerrada' && m === 'pc_revocada'),
    todo(sesiones),
  );
  igual('PCs: antes de revocar, la sesión de la PC servía', extra.sesionDeCaja.antes, 200);
  const tras = await new ClienteApi(estado.api, extra.ids.activa).llamar(
    'GET',
    '/syn/dispositivos?pagina=1&tamano=5',
    { token: extra.sesionDeCaja.token },
  );
  comprueba(
    'PCs: tras revocar, la sesión de la PC ya no sirve',
    tras.estado !== 200,
    `estado=${tras.estado}`,
  );

  // Conserva su caja e historial.
  igual(
    'Base: la caja sigue asignada a la PC revocada y autorizada de nuevo',
    sql(
      `SELECT LOWER(BIN_TO_UUID(pc_id)) FROM pos_caja WHERE id = ${enBinario(extra.cajaId)}`,
    )[0]?.[0],
    extra.ids.activa,
  );
  const acciones = sql(
    `SELECT accion FROM core_bitacora WHERE entidad = 'pc' AND entidad_id = ${enBinario(extra.ids.activa)} ORDER BY creado_en, id`,
  ).map((r) => r[0]);
  igual(
    'Base: bitácora de la PC con caja (alta, activar, suspender, reactivar, revocar)',
    acciones.filter((a) => a !== 'cambio').join(),
    'alta,activar,suspender,reactivar,revocar',
  );
  const hasta = new Date();
  const desde = new Date(hasta.getTime() - 30 * 86_400_000);
  const bit = await c.exigir(
    [200],
    'GET',
    `/core/bitacora?desde=${desde.toISOString()}&hasta=${hasta.toISOString()}&entidad=pc&entidadId=${extra.ids.activa}&pagina=1&tamano=50`,
    { token: t },
  );
  igual(
    'PCs: /core/bitacora da los mismos movimientos que la base',
    bit.total ?? bit.datos?.length,
    acciones.length,
  );
  const historial = D.historial ?? [];
  igual(
    'PCs: el historial en pantalla tiene los movimientos de la bitácora',
    historial.length,
    acciones.length,
  );
  for (const t2 of ['Registro', 'Activación', 'Suspensión', 'Reactivación', 'Revocación'])
    comprueba(
      `PCs: el historial muestra «${t2}»`,
      historial.some((h) => h.startsWith(t2)),
      todo(historial),
    );
  comprueba(
    'PCs: cada movimiento del historial dice fecha y usuario',
    historial.length > 0 && historial.every((h) => h.split(' · ').length >= 3),
    todo(historial),
  );

  limpieza(v, 'PCs');
}
