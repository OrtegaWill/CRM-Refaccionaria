// Capítulo de ADMINISTRACIÓN del recorrido «manual» (IT-1313; DEC-345): capturas de `docs/manual-usuario/administracion/` y
// `docs/manual-usuario/reportes/`. Se pide con `recorrido.mjs manual --capitulo administracion`. El guion está en
// `navegador/manual-administracion.mjs` (y ahí, la lista de capturas: `CAPTURAS`).
//
// Este capítulo corre PRIMERO (orden alfabético) y sus pantallas son las más delicadas: personas, roles, permisos, sucursales.
// Por eso se muestran sin cambiar nada de lo que usan los demás capítulos. `preparar` parte de la siembra común
// (`sembrar-manual.mjs`: el negocio, siete personas con su copia de rol, las ventas y los cortes del día) y agrega por la API,
// con datos inventados, solo dos registros NUEVOS que nadie más usa:
//   - un rol de la empresa, copia del rol de origen Vendedor con otro nombre, con un límite propio en el descuento a mano (para
//     que «Permisos de un rol con sus límites» muestre un número); no se asigna a nadie;
//   - una persona sin rol, desactivada (para que la lista de usuarios muestre más de un estado); sin rol no aparece en ninguna
//     lista de vendedores, cajeros ni responsables de otro capítulo.
// No se cambia ningún rol, permiso, parámetro, sucursal ni persona de la siembra común. La solicitud pendiente de la bandeja la
// pide el guion por la API justo antes de fotografiarla y la rechaza después (ver `navegador/manual-administracion.mjs`); la
// exportación de Reportes es del supervisor y solo él la ve.
// Antes de entregar al guion comprueba cada estado por la API (AC-1313-3): si alguno no se alcanzó, falla.
// IT-1406: con `--capitulo administracion` (solo ese) la copia lleva `pcConParDeClaves` (`banderas-recorrido.mjs`) y aquí se
// registran dos PCs más, también nuevas: la del navegador (tipo administración, con su código de activación para el guion) y una
// pendiente (para el código de alta de «07-pc-codigo-de-alta»). Con cualquier otra lista no se registra ninguna.
//
// Guarda: `manual.mjs` exige el entorno desechable que levanta `recorrido.mjs` antes de `sembrarManual` (`entornoDesechable`);
// este capítulo la repite antes de tocar la API, por si se llama solo.
import { banderasDelRecorrido } from './banderas-recorrido.mjs';
import { comprueba, igual, todo } from './comun.mjs';
import {
  PREFIJO_TERMINAL_DEL_RECORRIDO,
  entornoDesechable,
  exigirEntornoDesechable as exigirEnManual,
} from './manual.mjs';
import { planDeSiembra, textosDelPlan } from './sembrar-manual.mjs';
import { copiaDeRol } from './sembrar.mjs';
import {
  CAPTURAS,
  DAGA_CON_VISTO_BUENO,
  capturasHabilitadas,
  esperanCon,
} from './navegador/manual-administracion.mjs';

/** Textos que siembra o escribe este capítulo (todos inventados; la prueba los revisa con la regla 1). */
export const TEXTOS = Object.freeze({
  // La persona que se da de alta y se desactiva (sin rol).
  desactivado: Object.freeze({ acceso: 'auxiliar1', nombre: 'Ernesto Ibarra Solís' }),
  // Lo que el guion escribe en «Nuevo usuario» (no se guarda).
  usuarioNuevo: Object.freeze({ acceso: 'cajero3', nombre: 'Daniela Ruiz Cervantes' }),
  // El rol de la empresa: copia de un rol de origen, con un límite propio en un permiso que lo admite. Las listas de roles
  // (por nombre) y de usuarios (por acceso) muestran solo las filas que caben: el nombre lo pone entre las primeras.
  rol: Object.freeze({
    origen: 'Vendedor',
    nombre: 'Asesor de mostrador con descuento',
    // Otra fila que se espera a la vista: la copia de la siembra común de este rol de origen (también entre las primeras).
    otraCopiaDe: 'Administrador de empresa',
    permiso: 'ven.descuento.manual',
    limite: 5,
  }),
  // La solicitud de la bandeja: `vendedor1` (límite cero en el descuento a mano) pide este descuento; se rechaza tras la captura.
  // Un 5 %: deja el margen del producto (20 % sin descuento) arriba de cualquier margen mínimo que siembre otro capítulo, así
  // que la única excepción que pide es la del descuento.
  solicitud: Object.freeze({
    persona: 'vendedor1',
    descuento: 5,
    cantidad: 2,
    motivoDelRechazo: 'El precio de lista ya trae la promoción del mes',
  }),
  reportes: Object.freeze({
    reporte: 'ventas',
    ruta: '/reportes/ventas',
    titulo: 'Ventas por periodo',
    // Los grupos que se esperan en la lista (los que el supervisor ve con su copia del Administrador de empresa).
    grupos: Object.freeze(['Ventas', 'Inventario', 'Caja y cartera', 'Control']),
    // Más que los 93 días que se consultan en pantalla (de fábrica): la exportación se prepara en «Mis exportaciones».
    diasDeLaExportacion: 120,
    // Un día sin ventas para «Reporte sin datos»: antes de la instalación del recorrido.
    diasSinDatos: 60,
    // Desde IT-1338 (DEC-346), agrupado por día (el de fábrica) tampoco trae filas de días sin movimiento; antes traía una
    // por cada día (corridas 52731375678 y 52734399378: 1 fila). La captura sigue agrupando por vendedor, que solo trae a
    // quienes vendieron: un día sin ventas queda vacío y se ve «No hay movimientos del…».
    agruparSinDatos: Object.freeze({ clave: 'vendedor', etiqueta: 'Vendedor' }),
    agruparDeFabrica: 'Día',
  }),
  // IT-1406 (solo con la bandera de PCs): la PC que es el navegador y otra pendiente de activar.
  pcs: Object.freeze({
    propia: Object.freeze({ nombre: 'Oficina de administración', tipo: 'administracion' }),
    pendiente: Object.freeze({ nombre: 'Mostrador 2', tipo: 'mostrador' }),
  }),
});

/** Si la copia de esta corrida lleva `pcConParDeClaves` (la misma decisión que `recorrido.mjs` al compilarla). */
export const conBanderaDePcs = (argv = process.argv.slice(2)) =>
  banderasDelRecorrido(['manual'], argv).pcConParDeClaves;

/** Qué producto del plan (`planDeSiembra().productos`, por índice) lleva la solicitud de descuento (no se vende: responde 428). */
export const PRODUCTO_DE_LA_SOLICITUD = 2;

/** Días que la bitácora abre (los últimos 7, como la pantalla). */
export const DIAS_DE_BITACORA = 7;

const FECHA = /^\d{4}-\d{2}-\d{2}$/;

// ——— Guarda del entorno desechable (vive en `manual.mjs`; aquí se repite con el nombre del capítulo) ———

export { PREFIJO_TERMINAL_DEL_RECORRIDO, entornoDesechable };

/** Lanza si `estado` no es el entorno desechable (antes de cualquier llamada a la API). */
export const exigirEntornoDesechable = (estado) => exigirEnManual(estado, 'Manual administración');

// ——— Lo que se siembra, sin llamar a la API (puro: lo prueba `manual-administracion.prueba.mjs`) ———

/** AAAA-MM-DD más `n` días (en UTC: la fecha no tiene hora). */
export function masDias(fecha, n) {
  if (!FECHA.test(String(fecha))) throw new Error(`Fecha inesperada: ${fecha}`);
  const d = new Date(`${fecha}T00:00:00Z`);
  d.setUTCDate(d.getUTCDate() + n);
  return d.toISOString().slice(0, 10);
}

/** El nombre de la copia del rol de origen que dejó la siembra común (`planDeSiembra().roles`). */
export function copiaDeLaSiembra(origen, plan = planDeSiembra()) {
  const rol = plan.roles.find((r) => r.origen === origen);
  if (!rol) throw new Error(`La siembra común no trae la copia de «${origen}»`);
  return rol.nombre;
}

/**
 * Los permisos del rol nuevo: los de su origen, con el límite propio en el permiso elegido. Falla si el origen no lo trae
 * (la pantalla no tendría límite que mostrar).
 */
export function permisosConLimite(permisos, { permiso, limite }) {
  if (!(permisos ?? []).some((p) => p.permiso === permiso))
    throw new Error(`El rol de origen no trae el permiso ${permiso}`);
  return permisos.map((p) => ({
    permiso: p.permiso,
    limite: p.permiso === permiso ? limite : (p.limite ?? null),
  }));
}

/** Todo texto que este capítulo siembra o escribe en pantalla (con sus claves), para la regla 1 (AC-1313-1). */
export function textosDelCapitulo() {
  return textosDelPlan({ TEXTOS });
}

// ——— Comprobación de estados por la API (AC-1313-3) ———

/**
 * Lo que debe estar antes de fotografiar. `l` es lo leído por la API (ver `leerEstados`); devuelve la lista de problemas
 * (vacía: todo alcanzado).
 */
export function verificarEstados(l) {
  const p = [];
  const al = (que, n, minimo) => {
    if (!(Number(n) >= minimo)) p.push(`${que}: ${n ?? 'sin leer'} (se esperaban ${minimo} o más)`);
  };
  al('usuarios activos', l.usuarios?.activos, 2);
  if (l.usuarios?.desactivado !== 'desactivado')
    p.push(
      `${TEXTOS.desactivado.acceso}: ${l.usuarios?.desactivado ?? 'no está'} (se esperaba desactivado)`,
    );
  if (l.usuarios?.nuevo !== null)
    p.push(`ya existe un usuario ${TEXTOS.usuarioNuevo.acceso} (el alta del guion no se guarda)`);
  al('roles de origen', l.roles?.semilla, 1);
  if (l.roles?.nuevo?.esSemilla !== false)
    p.push(`rol «${TEXTOS.rol.nombre}»: ${todo(l.roles?.nuevo)} (se esperaba de la empresa)`);
  if (l.roles?.nuevo?.limite !== TEXTOS.rol.limite)
    p.push(
      `rol «${TEXTOS.rol.nombre}»: límite ${l.roles?.nuevo?.limite ?? 'sin leer'} (se esperaba ${TEXTOS.rol.limite})`,
    );
  if (l.roles?.nuevo?.asignado !== false)
    p.push(`rol «${TEXTOS.rol.nombre}»: asignado a alguien (no debe usarlo nadie)`);
  if (l.roles?.limiteDeQuienPide !== 0)
    p.push(
      `el descuento a mano de ${TEXTOS.solicitud.persona}: límite ${l.roles?.limiteDeQuienPide ?? 'sin leer'} (con 0 pide autorización)`,
    );
  al('sucursales con el nombre del negocio', l.sucursales, 1);
  al(`registros de la bitácora de los últimos ${DIAS_DE_BITACORA} días`, l.bitacora, 1);
  for (const g of TEXTOS.reportes.grupos)
    if (!l.reportes?.grupos?.includes(g)) p.push(`la lista de reportes no trae el grupo ${g}`);
  if (!l.reportes?.conVentas) p.push(`la lista de reportes no trae «${TEXTOS.reportes.titulo}»`);
  al('filas de ventas de hoy', l.reportes?.hoy, 1);
  if (l.reportes?.sinDatos !== 0)
    p.push(
      `filas de ventas del día sin datos: ${l.reportes?.sinDatos ?? 'sin leer'} (se esperaba ninguna)`,
    );
  return p;
}

const datosDe = (r) => r?.datos ?? (Array.isArray(r) ? r : []);

/** Lee por la API (con el administrador) lo que `verificarEstados` revisa. */
export async function leerEstados(c, t, ids, { ahora = new Date() } = {}) {
  const get = (ruta) => c.exigir([200], 'GET', ruta, { token: t });
  const usuarios = datosDe(await get('/core/usuarios?pagina=1&tamano=200'));
  const de = (acceso) => usuarios.find((u) => u.nombreAcceso === acceso);
  const roles = datosDe(await get('/core/roles?pagina=1&tamano=200'));
  const nuevo = await get(`/core/roles/${ids.rol}`);
  const deQuienPide = await get(`/core/roles/${ids.rolDeQuienPide}`);
  const limiteDe = (r, permiso) => {
    const x = (r?.permisos ?? []).find((y) => y.permiso === permiso);
    return x ? (x.limite ?? null) : undefined;
  };
  // ¿Alguien lleva el rol nuevo? Se revisan las asignaciones de cada persona.
  let asignado = false;
  for (const u of usuarios) {
    const a = await get(`/core/usuarios/${u.id}/asignaciones`);
    if (datosDe(a).some((x) => x.rolId === ids.rol)) asignado = true;
  }
  const sucursales = datosDe(await get('/core/sucursales?pagina=1&tamano=50'));
  const desde = new Date(ahora.getTime() - DIAS_DE_BITACORA * 86_400_000).toISOString();
  const bitacora = await get(
    `/core/bitacora?desde=${encodeURIComponent(desde)}&hasta=${encodeURIComponent(ahora.toISOString())}&pagina=1&tamano=1`,
  );
  const lista = await get('/rep');
  const R = TEXTOS.reportes;
  const ventas = async (dia, agrupar) =>
    datosDe(
      await get(
        `/rep/${R.reporte}?desde=${dia}&hasta=${dia}${agrupar ? `&agrupar=${agrupar}` : ''}&pagina=1&tamano=50`,
      ),
    ).length;
  return {
    usuarios: {
      activos: usuarios.filter((u) => u.estado === 'activo').length,
      desactivado: de(TEXTOS.desactivado.acceso)?.estado ?? null,
      nuevo: de(TEXTOS.usuarioNuevo.acceso)?.estado ?? null,
    },
    roles: {
      semilla: roles.filter((r) => r.esSemilla).length,
      nuevo: {
        esSemilla: nuevo?.esSemilla ?? null,
        limite: limiteDe(nuevo, TEXTOS.rol.permiso),
        asignado,
      },
      limiteDeQuienPide: limiteDe(deQuienPide, TEXTOS.rol.permiso),
    },
    sucursales: sucursales.filter((x) => x.nombre === ids.sucursal).length,
    bitacora: Number(bitacora?.total ?? datosDe(bitacora).length),
    reportes: {
      grupos: [...new Set(datosDe(lista).map((x) => x.grupo))],
      conVentas: datosDe(lista).some((x) => x.reporte === R.reporte && x.titulo === R.titulo),
      hoy: await ventas(ids.hoy),
      sinDatos: await ventas(masDias(ids.hoy, -R.diasSinDatos), R.agruparSinDatos.clave),
    },
  };
}

// ——— Siembra del capítulo ———

/**
 * IT-1406: registra la PC del navegador y la pendiente, y genera el código de activación de la primera (vale 15 minutos: este
 * capítulo corre primero y su guion lo usa al entrar). Devuelve lo que el guion necesita en `siembra.pc`.
 */
export async function registrarPcs(c, t) {
  const P = TEXTOS.pcs;
  const registrar = ({ nombre, tipo }) =>
    c.exigir([201], 'POST', '/syn/dispositivos', { token: t, cuerpo: { nombre, tipo } });
  const propia = await registrar(P.propia);
  await registrar(P.pendiente);
  const { codigo } = await c.exigir([201], 'POST', `/syn/dispositivos/${propia.id}/codigo`, {
    token: t,
  });
  if (!/^\d{8}$/.test(String(codigo ?? '')))
    throw new Error('Manual administración: el código de activación de la PC no tiene 8 dígitos');
  return { nombre: P.propia.nombre, pendiente: P.pendiente.nombre, codigo };
}

export async function preparar(
  c,
  s,
  { estado, plan = planDeSiembra(), ahora, pcConParDeClaves = conBanderaDePcs() } = {},
) {
  exigirEntornoDesechable(estado);
  const t = s.admin;
  const supervisor = s.usuarios?.supervisor1;
  const quienPide = s.usuarios?.[TEXTOS.solicitud.persona];
  if (!supervisor) throw new Error('Falta supervisor1 de la siembra común');
  if (!quienPide) throw new Error(`Falta ${TEXTOS.solicitud.persona} de la siembra común`);
  const codigo = plan.productos[PRODUCTO_DE_LA_SOLICITUD]?.codigo;
  const producto = s.productos?.[codigo];
  if (!producto) throw new Error(`Falta el producto ${codigo} de la siembra común`);

  // 1. El rol nuevo: copia del de origen, con su límite propio (nadie lo lleva).
  const R = TEXTOS.rol;
  const copia = await copiaDeRol(c, { admin: t }, R.origen, R.nombre);
  const leido = await c.exigir([200], 'GET', `/core/roles/${copia.id}`, { token: t });
  await c.exigir([200], 'PUT', `/core/roles/${copia.id}`, {
    token: t,
    cuerpo: {
      nombre: R.nombre,
      permisos: permisosConLimite(leido.permisos, R),
      version: leido.version,
    },
  });

  // 2. La persona desactivada, sin rol.
  const D = TEXTOS.desactivado;
  const alta = await c.exigir([201], 'POST', '/core/usuarios', {
    token: t,
    cuerpo: { nombreAcceso: D.acceso, nombre: D.nombre },
  });
  await c.exigir([200, 204], 'POST', `/core/usuarios/${alta.id}/desactivar`, { token: t });

  // 3. La fecha de la sucursal (la de «hoy» de los reportes) y el rol de quien pide la autorización.
  const hoy = (await c.exigir([200], 'GET', '/rep', { token: t }))?.hoy;
  if (!FECHA.test(String(hoy))) throw new Error(`GET /rep no dio la fecha de hoy: ${hoy}`);
  const nombreDeQuienPide = copiaDeLaSiembra(
    plan.usuarios.find((u) => u.acceso === TEXTOS.solicitud.persona)?.origen,
    plan,
  );
  const rolDeQuienPide = datosDe(
    await c.exigir([200], 'GET', '/core/roles?pagina=1&tamano=200', { token: t }),
  ).find((r) => r.nombre === nombreDeQuienPide);
  if (!rolDeQuienPide) throw new Error(`Falta el rol ${nombreDeQuienPide} de la siembra común`);

  // AC-1313-3: cada estado, por la API, antes de fotografiar.
  const sucursal = s.negocio?.sucursal ?? plan.negocio.sucursal;
  const estados = await leerEstados(
    c,
    t,
    { rol: copia.id, rolDeQuienPide: rolDeQuienPide.id, sucursal, hoy },
    { ahora },
  );
  const problemas = verificarEstados(estados);
  if (problemas.length)
    throw new Error('Manual administración: estados no alcanzados: ' + problemas.join(' | '));

  // IT-1406: con la bandera de PCs, las dos PCs (después de comprobar lo demás: si algo falló, no se registra ninguna).
  const pc = pcConParDeClaves ? await registrarPcs(c, t) : null;

  const S = TEXTOS.solicitud;
  return {
    // Con la bandera de PCs: la PC con la que el guion activa el navegador (y la pendiente de la captura 07).
    ...(pc ? { pc, pcConParDeClaves: true } : {}),
    // El guion abre sus sesiones por la API con la identidad de la terminal del recorrido (como `manual-caja`): sin ella el
    // servidor responde 403 de terminal no autorizada (corrida 52740142939).
    tokenTerminal: estado.tokenTerminal,
    supervisor: { acceso: supervisor.acceso, contrasena: supervisor.contrasena },
    // Quienes deben verse en la lista de usuarios (ordenada por acceso, solo las filas que caben): `admin` y la desactivada.
    usuariosALaVista: [plan.admin.nombre, D.nombre],
    usuarioNuevo: { ...TEXTOS.usuarioNuevo },
    rol: {
      nombre: R.nombre,
      otraCopia: copiaDeLaSiembra(R.otraCopiaDe, plan),
      permiso: R.permiso,
      limite: R.limite,
    },
    sucursal,
    solicitud: {
      persona: {
        acceso: quienPide.acceso,
        contrasena: quienPide.contrasena,
        nombre: quienPide.nombre,
      },
      conceptoId: producto.id,
      cantidad: S.cantidad,
      descuento: S.descuento,
      motivoDelRechazo: S.motivoDelRechazo,
    },
    reportes: {
      ruta: TEXTOS.reportes.ruta,
      titulo: TEXTOS.reportes.titulo,
      grupos: [...TEXTOS.reportes.grupos],
      hoy,
      desdeExportacion: masDias(hoy, -TEXTOS.reportes.diasDeLaExportacion),
      diaSinDatos: masDias(hoy, -TEXTOS.reportes.diasSinDatos),
      agruparSinDatos: TEXTOS.reportes.agruparSinDatos.etiqueta,
      agruparDeFabrica: TEXTOS.reportes.agruparDeFabrica,
    },
    estados,
  };
}

// ——— Comprobaciones del capítulo (las comunes —medida, `.txt`, palabras, correos— las hace `manual.mjs`) ———

/** Lo que cada captura debe mostrar (sin distinguir mayúsculas: las tablas ponen los encabezados en mayúsculas con CSS). */
export function textosEsperados(extra) {
  const r = extra.rol ?? {};
  const p = extra.solicitud?.persona ?? {};
  const R = extra.reportes ?? {};
  return {
    '01-usuarios': [
      'Usuarios',
      'Nuevo usuario',
      'Activo',
      'Desactivado',
      ...(extra.usuariosALaVista ?? [undefined]),
    ],
    // Lo escrito en los campos no sale en el texto visible: se buscan las etiquetas.
    '02-usuario-nuevo': ['Nuevo usuario', 'Nombre de acceso', 'Crear usuario', 'Cancelar'],
    '03-roles': [
      'Roles',
      'Nuevo rol',
      'Origen',
      'Semilla (plataforma)',
      'De la empresa',
      r.nombre,
      r.otraCopia,
    ],
    '04-rol-permisos': [`Rol ${r.nombre}`, 'Guardar cambios', 'Copiar este rol', `(${r.permiso})`],
    '05-sucursal': [
      'Sucursales y empresa',
      'Sucursales',
      'Empresa y organización',
      'Zona horaria',
      extra.sucursal,
    ],
    '06-pcs': ['PCs', 'Registrar PC', 'Método', 'Protección'],
    '07-pc-codigo-de-alta': ['Copiar', 'Listo'],
    '08-autorizaciones': ['Autorizaciones', 'Actualizar', 'Pendiente', 'Solicitante', p.nombre],
    '09-bitacora': ['Bitácora', 'Desde', 'Hasta', 'Entidad', 'Consultar', 'Ver'],
    '01-lista-de-reportes': [
      'Reportes',
      'Buscar un reporte',
      'Por periodo',
      'Al momento',
      ...(R.grupos ?? [undefined]),
    ],
    '02-reporte-con-filtros': [
      R.titulo,
      'Todos los reportes',
      'Consultar',
      'Hoy',
      'Ayer',
      'Importes en',
    ],
    '03-reporte-sin-datos': [R.titulo, 'No hay movimientos del', 'Consultar de nuevo'],
    '04-exportar': [
      'Exportar: Hoja de cálculo',
      'Exportar: PDF',
      'Mis exportaciones',
      'Cambió un filtro',
    ],
    '05-mis-exportaciones': [
      'Mis exportaciones',
      'Lista',
      'Descargar',
      'Hoja de cálculo',
      'PDF',
      R.titulo,
    ],
  };
}

export async function comprobar({ v, extra }) {
  const capturas = v.datos?.capturas ?? [];
  // IT-1406: con la bandera de PCs (lo dice `preparar`), también 06 y 07.
  const esperadas = capturasHabilitadas({
    esperan: esperanCon({ pcConParDeClaves: extra.pcConParDeClaves === true }),
  });
  // AC-1313-1 en la corrida: exactamente las capturas habilitadas, con su carpeta y su ruta. Los nombres se repiten entre
  // carpetas (01-…): la clave lleva la carpeta.
  const clave = (x) => `${x.carpeta}/${x.nombre} ${x.ruta}`;
  igual(
    'Manual administración: capturas tomadas (carpeta/nombre y ruta)',
    todo(capturas.map(clave).sort()),
    todo(esperadas.map(clave).sort()),
  );
  comprueba(
    'Manual administración: ninguna captura † sin visto bueno',
    capturas.every(
      (x) =>
        !CAPTURAS.find((y) => y.carpeta === x.carpeta && y.nombre === x.nombre)?.daga ||
        DAGA_CON_VISTO_BUENO.includes(x.nombre),
    ),
    todo(capturas.map((x) => `${x.carpeta}/${x.nombre}`)),
  );
  // Ninguna contraseña en el texto de una captura (el guion no escribe ninguna en pantalla).
  const secretas = [extra.supervisor?.contrasena, extra.solicitud?.persona?.contrasena].filter(
    Boolean,
  );
  comprueba(
    'Manual administración: ninguna contraseña en el texto de las capturas',
    capturas.every((x) => secretas.every((k) => !String(x.texto ?? '').includes(k))),
    todo(
      capturas
        .filter((x) => secretas.some((k) => String(x.texto ?? '').includes(k)))
        .map((x) => `${x.carpeta}/${x.nombre}`),
    ),
  );
  const debe = textosEsperados(extra);
  for (const x of capturas) {
    // El menú parte las palabras largas con guiones suaves: no cuentan al comparar.
    const texto = String(x.texto ?? '')
      .replace(/\u00AD/g, '')
      .toLocaleLowerCase('es');
    const faltan = (debe[x.nombre] ?? []).filter(
      (t) => !t || !texto.includes(String(t).toLocaleLowerCase('es')),
    );
    comprueba(
      `Manual administración · ${x.carpeta}/${x.nombre}: muestra lo que pide la ficha`,
      faltan.length === 0,
      todo(faltan),
    );
  }
  // AC-1313-3: los estados leídos por la API antes de fotografiar (en `preparar`) y los del guion (la solicitud pendiente y el
  // límite del rol en pantalla).
  igual(
    'Manual administración: estados alcanzados antes de fotografiar',
    todo(verificarEstados(extra.estados ?? {})),
    todo([]),
  );
  if (extra.pcConParDeClaves === true)
    igual(
      'Manual administración: el navegador se activó como la PC sembrada',
      todo(v.datos?.pcActivada ?? null),
      todo(extra.pc?.nombre ?? null),
    );
  const delGuion = Object.entries(v.datos?.estados ?? {}).filter(([, p]) => p.length);
  comprueba(
    'Manual administración: estados del guion alcanzados',
    delGuion.length === 0,
    todo(delGuion),
  );
}
