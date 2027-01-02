// Capítulo de PRIMEROS PASOS del recorrido «manual» (IT-1312; DEC-345): capturas de `docs/manual-usuario/primeros-pasos/` y
// `docs/manual-usuario/configuracion/`. Se pide con `recorrido.mjs manual --capitulo primeros-pasos`. El guion está en
// `navegador/manual-primeros-pasos.mjs` (y ahí, la lista de capturas: `CAPTURAS`).
//
// `preparar` parte de la siembra común (`sembrar-manual.mjs`: el negocio, las personas con su copia de rol, los motivos, los
// clientes) y agrega, con datos inventados, solo lo que piden los estados de los dos capítulos:
//   - una persona nueva, `encargado1`, con la copia del rol Administrador de empresa que dejó la siembra común y SIN cambiar su
//     contraseña temporal: el guion entra con ella y la pantalla pide el cambio (`02-cambio-de-contrasena`); la contraseña nueva
//     es al azar y no se imprime;
//   - dos tareas de seguimiento a su cargo (una para hoy y una vencida hace dos días; la API no admite fechas pasadas, así que la
//     fecha se mueve atrás en la base, como en el capítulo de Clientes) y sus dos avisos en la bandeja (`06-avisos`). Los avisos
//     los publica la tarea programada de CRM al minuto de arrancar y cada hora, y no hay ruta para publicarlos: aquí se escriben
//     en la base como los escribe esa tarea (mismo tipo, texto, severidad, enlace y clave única, y la marca en la tarea, así que
//     la tarea programada no los repite). Si la tarea programada ya los publicó, no se escribe nada;
//   - la descripción de dos parámetros de CORE trae «(valor de prueba)» desde su migración (`core/0005`) y se vería en la lista
//     de parámetros (`configuracion/01-parametros`): se quita en el entorno desechable, como la siembra común hace con las
//     formas de pago y las monedas. La migración no se toca: es un hallazgo de producto.
// Ningún valor sembrado cambia lo que ven los demás capítulos al vender, cobrar o ajustar: no se cambia ningún parámetro, rol,
// módulo ni serie; la persona y las tareas son nuevas y solo suyas. Las pantallas de Configuración se muestran sin cambiar nada.
// Antes de entregar al guion comprueba cada estado por la API (y por la base lo que la API no da): si alguno no se alcanzó, falla
// (AC-1312-3).
//
// Guarda: `manual.mjs` exige el entorno desechable que levanta `recorrido.mjs` antes de `sembrarManual` (`entornoDesechable`);
// este capítulo la repite antes de tocar la API, por si se llama solo.
import { randomBytes, randomUUID } from 'node:crypto';
import { buscarPalabrasProhibidas } from '../manual/comprobar-manual.mjs';
import { comprueba, igual, sql as sqlDelEntorno, todo } from './comun.mjs';
import {
  PREFIJO_TERMINAL_DEL_RECORRIDO,
  entornoDesechable,
  exigirEntornoDesechable as exigirEnManual,
} from './manual.mjs';
import { PARECE_CORREO, planDeSiembra, textosDelPlan } from './sembrar-manual.mjs';
import { banderasDelRecorrido } from './banderas-recorrido.mjs';
import {
  CAPTURAS,
  CON_DATOS_ILUSTRATIVOS,
  DAGA_CON_VISTO_BUENO,
  MARCADORES,
  PIE_DE_DATOS_ILUSTRATIVOS,
  capturasDeLaCorrida,
} from './navegador/manual-primeros-pasos.mjs';

/** Textos que siembra o escribe este capítulo (todos inventados; la prueba los revisa con la regla 1). */
export const TEXTOS = Object.freeze({
  // La persona que entra por primera vez; su rol es la copia de este rol de origen que dejó la siembra común.
  encargado: Object.freeze({
    acceso: 'encargado1',
    nombre: 'Rosa Elena Garza Villarreal',
    origen: 'Administrador de empresa',
  }),
  // Sus tareas: [asunto, índice del cliente en la siembra común, días desde hoy (negativo: se fecha atrás en la base)].
  tareas: Object.freeze([
    Object.freeze(['Confirmar el pedido de balatas para la flotilla', 7, 0]),
    Object.freeze(['Llamar para ofrecer el cambio de filtros', 8, -2]),
  ]),
  // Lo que se escribe en la ventana de comandos para filtrar la lista.
  filtroDeComandos: 'ca',
  // IT-1407 (solo con la bandera de PCs): la PC que es el navegador; su tipo no admite Venta.
  pc: Object.freeze({ nombre: 'Almacén de la sucursal', tipo: 'almacen' }),
});

/** Si la copia de esta corrida lleva `pcConParDeClaves` (la misma decisión que `recorrido.mjs` al compilarla). */
export const conBanderaDePcs = (argv = process.argv.slice(2)) =>
  banderasDelRecorrido(['manual'], argv).pcConParDeClaves;

/**
 * IT-1407: registra la PC de almacén del navegador y genera su código de activación (vale 15 minutos: el guion lo usa en
 * seguida). Devuelve lo que el guion necesita en `siembra.pc`.
 */
export async function registrarPc(c, t) {
  const P = TEXTOS.pc;
  const pc = await c.exigir([201], 'POST', '/syn/dispositivos', {
    token: t,
    cuerpo: { nombre: P.nombre, tipo: P.tipo },
  });
  const { codigo } = await c.exigir([201], 'POST', `/syn/dispositivos/${pc.id}/codigo`, {
    token: t,
  });
  if (!/^\d{8}$/.test(String(codigo ?? '')))
    throw new Error('Manual primeros pasos: el código de activación de la PC no tiene 8 dígitos');
  return { nombre: P.nombre, codigo };
}

/** Lo que la tarea programada de CRM escribe en la bandeja por cada tarea (`Recordatorios.cs` y `RevisarTareas.cs`). */
export const AVISOS_DE_TAREA = Object.freeze({
  porVencer: Object.freeze({
    tipo: 'crm.tarea.por_vencer',
    titulo: 'Tarea por vencer',
    mensaje: 'Una tarea de seguimiento a su cargo vence el ',
    severidad: 'info',
    marca: 'por_vencer_avisada_para',
  }),
  vencida: Object.freeze({
    tipo: 'crm.tarea.vencida',
    titulo: 'Tarea vencida',
    mensaje: 'Una tarea de seguimiento a su cargo venció el ',
    severidad: 'atencion',
    marca: 'vencida_avisada_para',
  }),
});

/** El enlace de un aviso de tarea (`AvisosDeCrm.EnlaceTarea`): la bandeja ofrece «Ir al origen». */
export const ENLACE_TAREA = 'crm.tarea';

/**
 * Lo que la migración `core/0005` deja en la descripción de dos parámetros y que la lista de parámetros mostraría (DEC-345). Se
 * quita en el entorno desechable; la migración no se toca.
 */
export const SQL_PARAMETROS_SIN_MARCA = Object.freeze([
  "UPDATE core_parametro_definicion SET descripcion = REPLACE(descripcion, ' (valor de prueba)', '') " +
    "WHERE descripcion LIKE '%(valor de prueba)%'",
]);

const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const FECHA = /^\d{4}-\d{2}-\d{2}$/;

/** Lanza si `x` no es un identificador (va entre comillas en una consulta). */
function exigirUuid(x, que) {
  if (!UUID.test(String(x))) throw new Error(`Identificador inesperado de ${que}: ${x}`);
  return String(x).toLowerCase();
}

// ——— Guarda del entorno desechable (vive en `manual.mjs`; aquí se repite con el nombre del capítulo) ———

export { PREFIJO_TERMINAL_DEL_RECORRIDO, entornoDesechable };

/** Lanza si `estado` no es el entorno desechable (antes de cualquier llamada a la API). */
export const exigirEntornoDesechable = (estado) => exigirEnManual(estado, 'Manual primeros pasos');

// ——— Lo que se siembra, sin llamar a la API (puro: lo prueba `manual-primeros-pasos.prueba.mjs`) ———

/** AAAA-MM-DD más `n` días (en UTC: la fecha no tiene hora). */
export function masDias(fecha, n) {
  if (!FECHA.test(String(fecha))) throw new Error(`Fecha inesperada: ${fecha}`);
  const d = new Date(`${fecha}T00:00:00Z`);
  d.setUTCDate(d.getUTCDate() + n);
  return d.toISOString().slice(0, 10);
}

/** El nombre de la copia del rol de origen que dejó la siembra común (`planDeSiembra().roles`). */
export function rolDelEncargado(plan = planDeSiembra()) {
  const rol = plan.roles.find((r) => r.origen === TEXTOS.encargado.origen);
  if (!rol) throw new Error(`La siembra común no trae la copia de «${TEXTOS.encargado.origen}»`);
  return rol.nombre;
}

/**
 * Las consultas que escriben el aviso de una tarea como lo hace la tarea programada de CRM, en una transacción con la tarea
 * bloqueada. No escribe nada si la tarea ya tiene la marca de esa fecha (la tarea programada ya avisó) o si el aviso ya existe.
 */
export function sqlAvisoDeTarea(tareaId, clase, avisoId = randomUUID()) {
  const a = AVISOS_DE_TAREA[clase];
  if (!a) throw new Error(`Aviso de tarea desconocido: ${clase}`);
  const t = exigirUuid(tareaId, 'la tarea');
  const id = exigirUuid(avisoId, 'el aviso');
  const fila = `UUID_TO_BIN('${t}')`;
  const clave = `CONCAT('${a.tipo}:', BIN_TO_UUID(t.id), ':', DATE_FORMAT(t.fecha_compromiso, '%Y-%m-%d'))`;
  return [
    'SET NAMES utf8mb4',
    'START TRANSACTION',
    `SELECT 1 FROM crm_tarea WHERE id = ${fila} FOR UPDATE`,
    'INSERT INTO core_aviso (id, empresa_id, sucursal_id, tipo, titulo, mensaje, destino_usuario_id, destino_rol_id, ' +
      'enlace_tipo, enlace_id, clave_unica, severidad, creado_en, vence_en) ' +
      `SELECT UUID_TO_BIN('${id}'), t.empresa_id, t.sucursal_id, '${a.tipo}', '${a.titulo}', ` +
      `CONCAT('${a.mensaje}', DATE_FORMAT(t.fecha_compromiso, '%d/%m/%Y'), '.'), t.responsable_id, NULL, ` +
      `'${ENLACE_TAREA}', t.id, ${clave}, '${a.severidad}', UTC_TIMESTAMP(3), NULL ` +
      `FROM crm_tarea t WHERE t.id = ${fila} AND t.estado = 'abierta' ` +
      `AND (t.${a.marca} IS NULL OR t.${a.marca} <> t.fecha_compromiso) ` +
      `AND NOT EXISTS (SELECT 1 FROM core_aviso x WHERE x.empresa_id = t.empresa_id AND x.clave_unica = ${clave})`,
    `UPDATE crm_tarea SET ${a.marca} = fecha_compromiso WHERE id = ${fila}`,
    'COMMIT',
  ].join(';\n');
}

/** Todo texto que este capítulo siembra o escribe en pantalla (con sus claves), para la regla 1 (AC-1312-1). */
export function textosDelCapitulo(plan = planDeSiembra()) {
  return textosDelPlan({
    TEXTOS,
    avisos: Object.values(AVISOS_DE_TAREA).map(({ titulo, mensaje }) => ({ titulo, mensaje })),
    rol: rolDelEncargado(plan),
  });
}

// ——— Comprobación de estados por la API (AC-1312-3) ———

/**
 * Lo que debe estar antes de fotografiar. `l` es lo leído (ver `leerEstados`); devuelve la lista de problemas (vacía: todo
 * alcanzado).
 */
export function verificarEstados(l) {
  const p = [];
  const al = (que, n, minimo) => {
    if (!(Number(n) >= minimo)) p.push(`${que}: ${n ?? 'sin leer'} (se esperaban ${minimo} o más)`);
  };
  if (l.encargado?.debeCambiar !== true)
    p.push(`${TEXTOS.encargado.acceso}: no pide cambiar la contraseña (${todo(l.encargado)})`);
  al('tareas abiertas del encargado', l.tareas?.abiertas, TEXTOS.tareas.length);
  al('tareas vencidas del encargado', l.tareas?.vencidas, 1);
  for (const a of Object.values(AVISOS_DE_TAREA))
    if (!l.avisos?.includes(a.tipo)) p.push(`bandeja del encargado: falta «${a.titulo}»`);
  al('parámetros', l.parametros?.total, 1);
  if (l.parametros?.prohibidas?.length)
    p.push(`parámetros con palabras prohibidas: ${todo(l.parametros.prohibidas)}`);
  al('motivos activos', l.motivos?.total, 1);
  if (l.motivos?.prohibidas?.length)
    p.push(`motivos con palabras prohibidas: ${todo(l.motivos.prohibidas)}`);
  al('series de folios', l.series, 1);
  al('módulos', l.modulos?.total, 1);
  if (l.modulos?.prohibidas?.length)
    p.push(`módulos con palabras prohibidas: ${todo(l.modulos.prohibidas)}`);
  // IT-1450: 05 y 06 se fotografían con datos ilustrativos solo si el servidor real no tiene licencia ni versiones en espera.
  if (l.servidorReal?.licencia !== 'sin_licencia')
    p.push(`el servidor real no está sin licencia: ${todo(l.servidorReal?.licencia ?? null)}`);
  if (l.servidorReal?.versionesEnEspera !== 0)
    p.push(
      `el servidor real tiene versiones en espera: ${todo(l.servidorReal?.versionesEnEspera ?? null)}`,
    );
  return p;
}

/**
 * IT-1450: lo que el servidor REAL tiene en Licencia y Versiones en espera, leído por la API antes de fotografiar con los
 * datos ilustrativos. Primero con el administrador; si no tiene permiso, con el supervisor, que es quien ve las pantallas.
 */
export async function leerServidorReal(c, t, supervisor) {
  let token = t;
  const leer = async (ruta) => {
    let r = await c.llamar('GET', ruta, { token });
    if (r.estado === 403 && token === t && typeof c.iniciarSesion === 'function') {
      token = (await c.iniciarSesion(supervisor.acceso, supervisor.contrasena)).token;
      r = await c.llamar('GET', ruta, { token });
    }
    if (r.estado !== 200)
      throw new Error(`GET ${ruta}: ${r.estado} ${String(r.texto ?? '').slice(0, 200)}`);
    return r.cuerpo;
  };
  const licencia = await leer('/core/licencia');
  const versiones = await leer('/syn/versiones/en-espera');
  return {
    licencia: licencia?.estado ?? null,
    versionesEnEspera: Array.isArray(versiones?.elementos) ? versiones.elementos.length : null,
  };
}

const datosDe = (r) => r?.datos ?? (Array.isArray(r) ? r : []);
const conProhibidas = (textos) =>
  textos.filter((t) => buscarPalabrasProhibidas(String(t ?? '')).length || PARECE_CORREO.test(t));

/** Lee por la API (con el administrador) y por la base (lo que la API no da) lo que `verificarEstados` revisa. */
export async function leerEstados(c, t, ids, { sql = sqlDelEntorno } = {}) {
  const get = (ruta) => c.exigir([200], 'GET', ruta, { token: t });
  const usuario = await get(`/core/usuarios/${ids.encargado}`);
  const parametros = datosDe(await get('/core/parametros?pagina=1&tamano=200'));
  const motivos = datosDe(await get('/core/catalogos/motivos?pagina=1&tamano=50&activo=true'));
  const series = datosDe(await get('/core/series?pagina=1&tamano=50'));
  const modulos = datosDe(await get('/core/modulos'));
  const u = exigirUuid(ids.encargado, 'el encargado');
  if (!FECHA.test(String(ids.hoy))) throw new Error(`Fecha inesperada: ${ids.hoy}`);
  const [abiertas, vencidas] = sql(
    `SELECT COUNT(*), COALESCE(SUM(fecha_compromiso < '${ids.hoy}'), 0) FROM crm_tarea ` +
      `WHERE responsable_id = UUID_TO_BIN('${u}') AND estado = 'abierta'`,
  )[0] ?? [null, null];
  const avisos = sql(
    `SELECT tipo FROM core_aviso WHERE destino_usuario_id = UUID_TO_BIN('${u}') ORDER BY tipo`,
  ).map((f) => f[0]);
  return {
    encargado: { debeCambiar: usuario?.debeCambiarContrasena ?? null },
    tareas: { abiertas: Number(abiertas), vencidas: Number(vencidas) },
    avisos,
    parametros: {
      total: parametros.length,
      prohibidas: conProhibidas(parametros.flatMap((x) => [x.descripcion, x.codigo])),
    },
    motivos: {
      total: motivos.length,
      prohibidas: conProhibidas(motivos.flatMap((x) => [x.descripcion, x.clave])),
    },
    series: series.length,
    modulos: {
      total: modulos.length,
      prohibidas: conProhibidas(modulos.map((x) => x.nombre)),
    },
  };
}

// ——— Siembra del capítulo ———

/**
 * La fecha de hoy en la sucursal, como la da la API de CRM (`GET /crm/pendientes`). Si el administrador no tiene permiso de
 * seguimiento, la pide el supervisor (copia del Administrador de empresa, que sí lo tiene).
 */
async function fechaDeLaSucursal(c, admin, supervisor) {
  let r = await c.llamar('GET', '/crm/pendientes', { token: admin });
  if (r.estado === 403 && typeof c.iniciarSesion === 'function') {
    const sesion = await c.iniciarSesion(supervisor.acceso, supervisor.contrasena);
    r = await c.llamar('GET', '/crm/pendientes', { token: sesion.token });
  }
  if (r.estado !== 200 || !FECHA.test(String(r.cuerpo?.fecha)))
    throw new Error(
      `GET /crm/pendientes no dio la fecha: ${r.estado} ${String(r.texto ?? '').slice(0, 200)}`,
    );
  return r.cuerpo.fecha;
}

/** Contraseña al azar de 8 caracteres (la política del servidor admite de 4 a 8). Nunca se imprime. */
const claveAlAzar = () => randomBytes(6).toString('base64url').slice(0, 8);

export async function preparar(
  c,
  s,
  {
    estado,
    plan = planDeSiembra(),
    sql = sqlDelEntorno,
    contrasenaNueva = claveAlAzar(),
    pcConParDeClaves = conBanderaDePcs(),
  } = {},
) {
  exigirEntornoDesechable(estado);
  const t = s.admin;
  const supervisor = s.usuarios?.supervisor1;
  if (!supervisor) throw new Error('Falta supervisor1 de la siembra común');

  // 1. La persona nueva, con la copia del rol Administrador de empresa y su contraseña temporal intacta.
  const nombreDelRol = rolDelEncargado(plan);
  const rol = datosDe(await c.exigir([200], 'GET', '/core/roles', { token: t })).find(
    (r) => r.nombre === nombreDelRol,
  );
  if (!rol) throw new Error(`Falta el rol ${nombreDelRol} de la siembra común`);
  const E = TEXTOS.encargado;
  const alta = await c.exigir([201], 'POST', '/core/usuarios', {
    token: t,
    cuerpo: { nombreAcceso: E.acceso, nombre: E.nombre },
  });
  await c.exigir([201], 'POST', `/core/usuarios/${alta.id}/asignaciones`, {
    token: t,
    cuerpo: { rolId: rol.id, tipoAlcance: 'empresa', alcanceId: s.empresaId },
  });
  if (!alta.contrasenaTemporal)
    throw new Error('El alta del encargado no trajo contraseña temporal');
  const encargadoId = exigirUuid(alta.id, 'el encargado');

  // 2. Sus tareas de seguimiento (la fecha de la sucursal la da la API); la vencida se fecha atrás en la base.
  const hoy = await fechaDeLaSucursal(c, t, supervisor);
  const tareas = [];
  for (const [asunto, i, dias] of TEXTOS.tareas) {
    const cliente = s.clientes?.[i];
    if (!cliente) throw new Error(`Falta el cliente ${i} de la siembra común`);
    const tarea = await c.exigir([200, 201], 'POST', '/crm/tareas', {
      token: t,
      cuerpo: {
        terceroId: cliente.id,
        asunto,
        responsableId: encargadoId,
        fechaCompromiso: masDias(hoy, Math.max(0, dias)),
      },
    });
    const id = exigirUuid(tarea?.id, 'la tarea');
    if (dias < 0)
      sql(
        `UPDATE crm_tarea SET fecha_compromiso = '${masDias(hoy, dias)}' WHERE id = UUID_TO_BIN('${id}')`,
      );
    tareas.push({ id, clase: dias < 0 ? 'vencida' : 'porVencer' });
  }

  // 3. Los avisos de esas tareas, como los escribe la tarea programada de CRM (sin repetir los que ya escribió).
  for (const x of tareas) sql(sqlAvisoDeTarea(x.id, x.clase));

  // 4. Parámetros sin «(valor de prueba)» en la descripción (entorno desechable; la migración no se toca).
  for (const q of SQL_PARAMETROS_SIN_MARCA) sql(q);

  // AC-1312-3: cada estado, por la API (y la base), antes de fotografiar.
  const estados = {
    ...(await leerEstados(c, t, { encargado: encargadoId, hoy }, { sql })),
    servidorReal: await leerServidorReal(c, t, supervisor),
  };
  const problemas = verificarEstados(estados);
  if (problemas.length)
    throw new Error('Manual primeros pasos: estados no alcanzados: ' + problemas.join(' | '));

  // IT-1407: con la bandera de PCs, la PC de almacén (después de comprobar lo demás: si algo falló, no se registra).
  const pc = pcConParDeClaves ? await registrarPc(c, t) : null;

  return {
    ...(pc ? { pc, pcConParDeClaves: true } : {}),
    encargado: {
      acceso: E.acceso,
      temporal: alta.contrasenaTemporal,
      nueva: contrasenaNueva,
    },
    supervisor: { acceso: supervisor.acceso, contrasena: supervisor.contrasena },
    negocio: { empresa: s.negocio?.empresa ?? plan.negocio.empresa },
    filtroDeComandos: TEXTOS.filtroDeComandos,
    motivo: plan.motivos.find((m) => m.clave === 'ENT')?.descripcion ?? null,
    avisos: Object.values(AVISOS_DE_TAREA).map((a) => a.titulo),
    estados,
  };
}

// ——— Comprobaciones del capítulo (las comunes —medida, `.txt`, palabras, correos— las hace `manual.mjs`) ———

/** Lo que cada captura debe mostrar (sin distinguir mayúsculas: las tablas ponen los encabezados en mayúsculas con CSS). */
export function textosEsperados(extra) {
  return {
    '01-inicio-sesion': ['Iniciar sesión', 'Usuario', 'Contraseña', 'Entrar'],
    '02-cambio-de-contrasena': [
      'Cambie su contraseña',
      'Contraseña actual',
      'Contraseña nueva',
      'Repita la contraseña nueva',
      'Cambiar contraseña',
    ],
    '03-inicio-tablero': [
      'Lo que pide atención hoy',
      'Accesos rápidos',
      'Buscar cualquier cosa',
      'Mis pendientes',
      'Vencidas',
      'Para hoy',
    ],
    '04-riel-y-encabezado': ['Comandos', 'Inicio', 'Existencias', extra.negocio?.empresa],
    '05-paleta-de-comandos': ['Ir a', 'Caja', 'Catálogo'],
    '06-avisos': [
      'Marcar todos como leídos',
      'Sin leer',
      'Informativo',
      'Atención',
      ...(extra.avisos ?? []),
    ],
    '07-pc-no-autorizada': ['Esta PC no está autorizada', 'Cerrar sesión'],
    '08-modulo-no-disponible': ['Esta PC no abre Venta', 'Volver al inicio'],
    '09-pantalla-bloqueada': ['Pantalla bloqueada', 'Contraseña', 'Desbloquear', 'Cerrar sesión'],
    '01-parametros': [
      'Parámetros',
      'Buscar por nombre o código',
      'Valor efectivo',
      'Nivel',
      'Editar',
    ],
    '02-motivos': ['Catálogos generales', 'Nuevo elemento', 'Motivos', extra.motivo],
    '03-series': ['Series de folios', 'Nueva serie', 'Prefijo', 'Siguiente'],
    '04-modulos': ['Módulos', 'Habilitado', 'Obligatorio'],
    '05-licencia': [
      'Licencia',
      'Derechos',
      'Hasta',
      'Activa',
      MARCADORES.organizacion,
      PIE_DE_DATOS_ILUSTRATIVOS,
    ],
    '06-versiones-en-espera': [
      'Versiones en espera',
      'Proporción',
      'Confirmar',
      'Rechazar',
      PIE_DE_DATOS_ILUSTRATIVOS,
    ],
  };
}

export async function comprobar({ v, extra }) {
  const capturas = v.datos?.capturas ?? [];
  // IT-1407: con la bandera de PCs (lo dice `preparar`), solo 08, en la PC de almacén.
  const conPc = extra.pcConParDeClaves === true;
  const esperadas = capturasDeLaCorrida({ pcConParDeClaves: conPc });
  if (conPc)
    igual(
      'Manual primeros pasos: el navegador se activó como la PC de almacén',
      todo(v.datos?.pcActivada ?? null),
      todo(extra.pc?.nombre ?? null),
    );
  // AC-1312-1 en la corrida: exactamente las capturas habilitadas, con su carpeta y su ruta. Los nombres se repiten entre
  // carpetas (01-…): la clave lleva la carpeta.
  const clave = (x) => `${x.carpeta}/${x.nombre} ${x.ruta}`;
  igual(
    'Manual primeros pasos: capturas tomadas (carpeta/nombre y ruta)',
    todo(capturas.map(clave).sort()),
    todo(esperadas.map(clave).sort()),
  );
  comprueba(
    'Manual primeros pasos: ninguna captura † sin visto bueno',
    capturas.every(
      (x) =>
        !CAPTURAS.find((y) => y.carpeta === x.carpeta && y.nombre === x.nombre)?.daga ||
        DAGA_CON_VISTO_BUENO.includes(x.nombre),
    ),
    todo(capturas.map((x) => `${x.carpeta}/${x.nombre}`)),
  );
  // La contraseña que escribe el guion nunca está en el texto de una captura (los campos de contraseña no lo muestran).
  const secretas = [extra.encargado?.temporal, extra.encargado?.nueva].filter(Boolean);
  comprueba(
    'Manual primeros pasos: ninguna contraseña en el texto de las capturas',
    capturas.every((x) => secretas.every((k) => !String(x.texto ?? '').includes(k))),
    todo(
      capturas
        .filter((x) => secretas.some((k) => String(x.texto ?? '').includes(k)))
        .map((x) => x.nombre),
    ),
  );
  const debe = textosEsperados(extra);
  for (const x of capturas) {
    // El menú parte las palabras largas con guiones suaves («Existen\u00ADcias»): no cuentan al comparar.
    const texto = String(x.texto ?? '')
      .replace(/\u00AD/g, '')
      .toLocaleLowerCase('es');
    const faltan = (debe[x.nombre] ?? []).filter(
      (t) => !t || !texto.includes(String(t).toLocaleLowerCase('es')),
    );
    comprueba(
      `Manual primeros pasos · ${x.carpeta}/${x.nombre}: muestra lo que pide la ficha`,
      faltan.length === 0,
      todo(faltan),
    );
  }
  // IT-1450: los datos ilustrativos solo se sirvieron en las dos lecturas y nada intentó escribir.
  const ilustradas = capturas.filter((x) => CON_DATOS_ILUSTRATIVOS.includes(x.nombre));
  if (ilustradas.length) {
    const del = v.datos?.delEjemplo ?? {};
    igual(
      'Manual primeros pasos: los datos ilustrativos no escribieron nada',
      todo(del.cortadas ?? null),
      todo([]),
    );
    comprueba(
      'Manual primeros pasos: los datos ilustrativos se sirvieron en las lecturas de Licencia y Versiones en espera',
      ilustradas.every((x) =>
        (del.servidas ?? []).includes(
          x.nombre === '05-licencia' ? 'licencia' : 'versiones en espera',
        ),
      ),
      todo(del.servidas ?? null),
    );
  }
  // AC-1312-3: los estados que se leyeron antes de fotografiar.
  igual(
    'Manual primeros pasos: estados alcanzados antes de fotografiar',
    todo(verificarEstados(extra.estados ?? {})),
    todo([]),
  );
}
