// Capítulo de TRASPASOS ENTRE SUCURSALES del recorrido «manual» (IT-1332; DEC-345): las capturas de
// `docs/manual-usuario/traspasos-entre-sucursales/`. Se pide con `recorrido.mjs manual --capitulo traspasos-red`. El guion está
// en `navegador/manual-traspasos-red.mjs` (y ahí, la lista de capturas: `CAPTURAS`, y las que esperan sin la segunda sucursal:
// `PIDEN_SEGUNDA_SUCURSAL` y `SIMULAN_EL_CENTRAL`).
//
// El recorrido corre con una sola sucursal y sin servidor central (paso 4 de la ficha, comprobado en el servidor):
//   - pedir a otra sucursal (`POST /inv/solicitudes-red`) y crear un traspaso a sucursal (`POST /inv/traspasos` con
//     `sucursalDestinoId`) exigen otra sucursal activa de la empresa; sin ella responden `inv.traspaso.sucursal_no_valida` y
//     `GET /inv/sucursales-red` responde vacío;
//   - la solicitud recibida, el traspaso por recibir y la existencia de otras sucursales solo los escriben los aplicadores de
//     los eventos que entrega el central (SPEC-INV-003; `SolicitudRedAplicar`, `TraspasoEntranteAplicar`,
//     `ExistenciaRedAplicar`). Con el visto bueno del coordinador (31-dic), con la otra sucursal se toman con un ejemplo
//     inventado que recibe solo el navegador (`SIMULAN_EL_CENTRAL`); nunca se escribe en la base ni en el servidor.
//
// SEGUNDA SUCURSAL (Q-038, visto bueno del coordinador): solo cuando `traspasos-red` es el ÚNICO capítulo pedido en la corrida
// (`--capitulo traspasos-red`; `manual.mjs` no pasa la lista a los capítulos, así que se lee de los mismos argumentos con
// `capitulosPedidos`), `preparar` da de alta por la API una sucursal inventada (`TEXTOS.sucursal`) con `POST /core/sucursales`
// (abierta sin central: `EscrituraDelCentral` solo la cierra con un enlace vigente), en la base desechable de esa corrida. Con
// otros capítulos en la corrida NO la da de alta (saldría en sus capturas, p. ej. Administración > Sucursales): las seis
// capturas que la piden quedan pendientes con su motivo y la corrida no falla por eso. Los traspasos a esa sucursal los siembra
// el guion por la API después de fotografiar vacías las cuatro listas.
//
// Guarda: `manual.mjs` exige el entorno desechable que levanta `recorrido.mjs` antes de `sembrarManual`; este capítulo la
// repite antes de tocar la API, por si se llama solo.
import { comprueba, igual, todo } from './comun.mjs';
import {
  PREFIJO_TERMINAL_DEL_RECORRIDO,
  capitulosPedidos,
  descubrirCapitulos,
  entornoDesechable,
  exigirEntornoDesechable as exigirEnManual,
} from './manual.mjs';
import { planDeSiembra, textosDelPlan } from './sembrar-manual.mjs';
import {
  LISTAS,
  SIMULAN_EL_CENTRAL,
  TEXTOS_DEL_CENTRAL,
  TRASPASOS_A_SUCURSAL,
  capturasHabilitadas,
  estadosDelGuion,
  problemasDeListaVacia,
  problemasDeSucursalesRed,
  problemasDeTraspasosFinales,
} from './navegador/manual-traspasos-red.mjs';

/** El nombre con que se pide este capítulo (`--capitulo traspasos-red`). */
export const CAPITULO = 'traspasos-red';

/**
 * Lo que este capítulo siembra o escribe en pantalla, todo inventado (solo con la segunda sucursal): la sucursal que se da de
 * alta y los motivos que se escriben en los paneles y en los traspasos sembrados. La prueba los revisa con la regla 1.
 */
export const TEXTOS = Object.freeze({
  sucursal: Object.freeze({ codigo: 'NORTE', nombre: 'Refaccionaria Sucursal Norte' }),
  motivos: Object.freeze({
    solicitud: 'Piezas para pedidos de clientes',
    traspaso: 'Surtido de la semana',
    cierre: 'Mercancía extraviada en el traslado',
  }),
});

/** Lo que el almacenista necesita para ver las cinco pestañas del capítulo (los trae su rol de origen). */
export const PERMISOS = Object.freeze([
  'inv.traspaso.solicitar',
  'inv.traspaso.recibir',
  'inv.existencia.consultar',
  'cat.producto.consultar',
]);

/** Lo que el supervisor necesita para autorizar y para ver el cierre del 12 (solo con la segunda sucursal). */
export const PERMISOS_DEL_SUPERVISOR = Object.freeze([
  'inv.traspaso.autorizar',
  'inv.traspaso.solicitar',
]);

// ——— Guarda del entorno desechable (vive en `manual.mjs`; aquí se repite con el nombre del capítulo) ———

export { PREFIJO_TERMINAL_DEL_RECORRIDO, entornoDesechable };

/** Lanza si `estado` no es el entorno desechable (antes de cualquier llamada a la API). */
export const exigirEntornoDesechable = (estado) => exigirEnManual(estado, 'Manual traspasos-red');

/** Todo texto que este capítulo siembra o escribe en pantalla (con sus claves), para la regla 1 (AC-1332-1). */
export function textosDelCapitulo(textos = TEXTOS) {
  return textosDelPlan({ TEXTOS: textos });
}

// ——— Guarda de la segunda sucursal (Q-038) ———

/**
 * ¿Es `traspasos-red` el único capítulo pedido en esta corrida? Sin `--capitulo` se piden todos, así que no. Se lee de los
 * mismos argumentos que usa `manual.mjs` (que no pasa la lista a los capítulos).
 */
export function esElUnicoCapitulo(
  argv = process.argv.slice(2),
  disponibles = descubrirCapitulos(),
) {
  const pedidos = capitulosPedidos(argv, disponibles);
  return pedidos.length === 1 && pedidos[0] === CAPITULO;
}

// ——— Comprobación de estados por la API (AC-1332-3) ———

/**
 * Lo que debe estar antes de entrar al navegador. `l` es lo leído por la API (ver `leerEstados`); `sucursales`, las otras
 * sucursales que debe haber (ninguna, o solo la segunda). Lista de problemas.
 */
export function verificarEstados(l, { sucursales = [] } = {}) {
  const p = [];
  const tiene = new Set((l?.permisos ?? []).map((x) => x.permiso));
  for (const x of PERMISOS) if (!tiene.has(x)) p.push(`almacenista: le falta ${x}`);
  if (sucursales.length) {
    const sup = new Set((l?.permisosDelSupervisor ?? []).map((x) => x.permiso));
    for (const x of PERMISOS_DEL_SUPERVISOR) if (!sup.has(x)) p.push(`supervisor: le falta ${x}`);
  }
  p.push(...problemasDeSucursalesRed(l?.sucursalesRed, sucursales));
  for (const x of LISTAS) p.push(...problemasDeListaVacia(x.que, l?.listas?.[x.que]));
  // Lo que deja fuera a 03: ninguna solicitud recibida de otra sucursal.
  p.push(...problemasDeListaVacia('solicitudes recibidas', l?.recibidas));
  return p;
}

/** Lee por la API lo que `verificarEstados` revisa. `tokens`: el del administrador, el del almacenista y, si va, el del supervisor. */
export async function leerEstados(c, tokens) {
  const get = (ruta, token = tokens.almacenista) => c.exigir([200], 'GET', ruta, { token });
  const listas = {};
  for (const x of LISTAS) listas[x.que] = await get(x.api);
  return {
    permisos: (await get('/core/sesiones/permisos')).permisos ?? [],
    ...(tokens.supervisor
      ? {
          permisosDelSupervisor:
            (await get('/core/sesiones/permisos', tokens.supervisor)).permisos ?? [],
        }
      : {}),
    sucursalesRed: await get('/inv/sucursales-red'),
    listas,
    recibidas: await get('/inv/solicitudes-red?direccion=recibidas&pagina=1&tamano=1'),
  };
}

/**
 * Lo que el guion escribe y siembra con la segunda sucursal: el almacén de origen (y el que recibe), dos productos con
 * existencia de sobra en él y las cantidades de cada panel y de cada traspaso (ninguna se guarda en los paneles).
 */
export function lineasDeLaRed(s, plan = planDeSiembra()) {
  const a = plan.almacenes.find((x) => x.clave === 'PRINCIPAL');
  // Los dos primeros productos con existencia de sobra en el almacén principal (el envío del traspaso la descuenta).
  const elegidos = plan.productos.filter((p) => p.principal >= 15).slice(0, 2);
  if (elegidos.length < 2 || !s.almacenes?.PRINCIPAL)
    throw new Error(
      'Manual traspasos-red: la siembra común no trae el almacén o dos productos con existencia',
    );
  const linea = (p, cantidad) => {
    const x = s.productos?.[p.codigo];
    if (!x?.id) throw new Error(`Manual traspasos-red: la siembra común no trae ${p.codigo}`);
    return { conceptoId: x.id, codigo: p.codigo, cantidad };
  };
  const [p1, p2] = elegidos;
  return {
    almacen: { id: s.almacenes.PRINCIPAL, etiqueta: `${a.clave} · ${a.nombre}` },
    // El nombre de cada producto, para el ejemplo del central (03, 09 y 13).
    nombres: Object.fromEntries([p1, p2].map((p) => [p.codigo, p.nombre])),
    motivos: { ...TEXTOS.motivos },
    lineas: {
      solicitud: [linea(p1, 4), linea(p2, 2)],
      nuevo: [linea(p1, 3), linea(p2, 1)],
      autorizado: [linea(p1, 3), linea(p2, 2)],
      enviado: [linea(p1, 2), linea(p2, 1)],
    },
  };
}

export async function preparar(
  c,
  s,
  { estado, argv = process.argv.slice(2), disponibles, plan } = {},
) {
  exigirEntornoDesechable(estado);
  const conSegunda = esElUnicoCapitulo(argv, disponibles ?? descubrirCapitulos());
  const almacenista = s.usuarios?.almacenista1;
  const supervisor = s.usuarios?.supervisor1;
  if (!almacenista || !s.admin)
    throw new Error(
      'Manual traspasos-red: falta almacenista1 o el administrador de la siembra común',
    );
  if (conSegunda && !supervisor)
    throw new Error('Manual traspasos-red: falta supervisor1 de la siembra común');
  const red = conSegunda ? lineasDeLaRed(s, plan) : null;
  const tokens = {
    admin: s.admin,
    almacenista: (await c.iniciarSesion(almacenista.acceso, almacenista.contrasena)).token,
    ...(conSegunda
      ? { supervisor: (await c.iniciarSesion(supervisor.acceso, supervisor.contrasena)).token }
      : {}),
  };
  // Antes de dar de alta nada: ninguna otra sucursal y las listas vacías.
  const antes = await leerEstados(c, tokens);
  const problemas = verificarEstados(antes);
  if (problemas.length)
    throw new Error('Manual traspasos-red: estados no alcanzados: ' + problemas.join(' | '));
  const comun = {
    // El guion abre sus propias sesiones por la API (dentro del contenedor no está `cliente-api.mjs`).
    tokenTerminal: estado.tokenTerminal,
    almacenista: { acceso: almacenista.acceso, contrasena: almacenista.contrasena },
  };
  if (!conSegunda) return { ...comun, segundaSucursal: null, estados: antes };

  // La segunda sucursal, inventada, en la base desechable de esta corrida (Q-038).
  const alta = await c.exigir([201], 'POST', '/core/sucursales', {
    token: tokens.admin,
    cuerpo: { codigo: TEXTOS.sucursal.codigo, nombre: TEXTOS.sucursal.nombre },
  });
  const segundaSucursal = { id: alta.id, nombre: alta.nombre };
  const estados = await leerEstados(c, tokens);
  const despues = verificarEstados(estados, { sucursales: [segundaSucursal] });
  if (despues.length)
    throw new Error('Manual traspasos-red: estados no alcanzados: ' + despues.join(' | '));
  return {
    ...comun,
    supervisor: { acceso: supervisor.acceso, contrasena: supervisor.contrasena },
    // La propia: el ejemplo del central (03) la lleva como origen de la solicitud recibida.
    sucursalId: s.sucursalId,
    segundaSucursal,
    red,
    estados,
  };
}

// ——— Comprobaciones del capítulo (las comunes —medida, `.txt`, palabras, correos— las hace `manual.mjs`) ———

/**
 * Lo que cada captura tomada debe mostrar (sin distinguir mayúsculas): el título de la pestaña o del panel, sus campos o
 * botones y, con la segunda sucursal, su nombre y los códigos de los productos. Solo texto visible. `extra` es lo que dejó
 * `preparar` (sin él, solo las cuatro listas: lo de la corrida sin segunda sucursal).
 */
export function textosEsperados(extra = {}) {
  const listas = {
    '01-solicitudes-lista': [
      'Solicitudes a otras sucursales',
      'Nueva solicitud',
      'Tipo',
      'Estado',
      'No hay solicitudes con ese filtro',
    ],
    '04-traspasos-lista': [
      'Traspasos a sucursal',
      'Nuevo traspaso a sucursal',
      'Estado',
      'No hay traspasos con ese filtro',
    ],
    '08-por-recibir-lista': [
      'Traspasos por recibir',
      'Estado',
      'No hay traspasos por recibir con ese filtro',
    ],
    '10-seguimiento-lista': [
      'Seguimiento de traspasos a sucursal',
      'Estado',
      'No hay traspasos a sucursal con ese estado',
    ],
  };
  const otra = extra.segundaSucursal?.nombre;
  const l = extra.red?.lineas;
  if (!otra || !l) return listas;
  const codigos = (cual) => l[cual].map((x) => x.codigo);
  return {
    ...listas,
    '02-solicitud-nueva': [
      'Nueva solicitud a otra sucursal',
      'Pedir a la sucursal',
      otra,
      'Almacén que recibirá',
      'Productos',
      'Enviar solicitud',
      ...codigos('solicitud'),
    ],
    '05-traspaso-nuevo': [
      'Nuevo traspaso a sucursal',
      'Almacén de origen',
      'Sucursal de destino',
      otra,
      'Solicitar traspaso',
      ...codigos('nuevo'),
    ],
    '06-traspaso-detalle': [
      'Autorizado',
      'Almacén de origen',
      'Sucursal de destino',
      otra,
      'Solicitó',
      'Vista de impresión',
      'Enviar',
      ...codigos('autorizado'),
    ],
    '07-hoja-de-envio': [
      'Enviado',
      'Sucursal de destino',
      otra,
      'Vista de impresión: use «Imprimir» y entregue la hoja con la mercancía.',
      'Imprimir',
      'Volver al detalle',
      ...codigos('enviado'),
    ],
    '11-seguimiento-enviar': [
      'Autorizado',
      'Sucursal de destino',
      otra,
      'Diferencia',
      'Enviar',
      ...codigos('autorizado'),
    ],
    '03-solicitud-recibida': [
      'Solicitada',
      'Pide la sucursal',
      otra,
      TEXTOS_DEL_CENTRAL.folioSolicitud,
      TEXTOS_DEL_CENTRAL.motivoSolicitud,
      'Crear traspaso',
      ...codigos('solicitud'),
    ],
    '09-recibir-traspaso': [
      'Por recibir',
      'Folio de la sucursal que envió',
      TEXTOS_DEL_CENTRAL.folioTraspaso,
      'Sucursal de origen',
      otra,
      'Almacén que recibe',
      'En tránsito',
      'Recibir ahora',
      'Registrar recepción',
      ...codigos('autorizado'),
    ],
    '13-existencia-otras-sucursales': [
      'Existencia en otras sucursales',
      'Hay existencia reportada en otra sucursal',
      otra,
      'Dato al',
      'Vigente',
      l.autorizado[0].codigo,
    ],
    '12-seguimiento-cerrar': [
      'Enviado',
      'Sucursal de destino',
      otra,
      'Diferencia',
      'Hay diferencia entre lo enviado y lo recibido',
      'Motivo del cierre',
      'Cerrar traspaso',
      ...codigos('enviado'),
    ],
  };
}

export async function comprobar({ c, s, v, extra }) {
  const capturas = v.datos?.capturas ?? [];
  const segunda = extra.segundaSucursal ?? null;
  const esperadas = capturasHabilitadas({ segundaSucursal: Boolean(segunda) });
  // AC-1332-1 en la corrida: exactamente las capturas habilitadas, con su carpeta y su ruta.
  const clave = (x) => `${x.carpeta}/${x.nombre} ${x.ruta}`;
  igual(
    'Manual traspasos-red: capturas tomadas (carpeta/nombre y ruta)',
    todo(capturas.map(clave).sort()),
    todo(esperadas.map(clave).sort()),
  );
  const debe = textosEsperados(extra);
  for (const x of capturas) {
    const texto = String(x.texto ?? '').toLocaleLowerCase('es');
    const faltan = (debe[x.nombre] ?? [undefined]).filter(
      (t) => !t || !texto.includes(String(t).toLocaleLowerCase('es')),
    );
    comprueba(
      `Manual traspasos-red · ${x.carpeta}/${x.nombre}: muestra lo que pide la ficha`,
      faltan.length === 0,
      todo(faltan),
    );
  }
  // AC-1332-3: lo comprobado antes de fotografiar (en `preparar` y en el guion).
  const otras = segunda ? [segunda] : [];
  igual(
    'Manual traspasos-red: estados de la preparación alcanzados',
    todo(verificarEstados(extra.estados ?? {}, { sucursales: otras })),
    todo([]),
  );
  const delGuion = v.datos?.estados ?? {};
  for (const e of estadosDelGuion({ capturas: esperadas }))
    igual(
      `Manual traspasos-red: estado «${e}» comprobado por la API`,
      todo(delGuion[e] ?? ['no se comprobó']),
      todo([]),
    );
  // El ejemplo del central: el navegador recibió cada lectura que se fotografió y no escribió nada.
  if (esperadas.some((x) => Object.hasOwn(SIMULAN_EL_CENTRAL, x.nombre))) {
    const reg = v.datos?.delCentral ?? {};
    igual(
      'Manual traspasos-red: el ejemplo del central no escribió nada',
      todo(reg.cortadas ?? ['no se instaló']),
      todo([]),
    );
  }
  // Después del recorrido, por la API: no quedó más que lo sembrado (la otra sucursal, si va, y sus dos traspasos); los
  // paneles se cerraron sin guardar.
  if (!c || !s?.admin) return;
  const get = (ruta) => c.exigir([200], 'GET', ruta, { token: s.admin });
  igual(
    `Manual traspasos-red: después del recorrido, ${segunda ? 'solo la otra sucursal' : 'sin otra sucursal'}`,
    todo(problemasDeSucursalesRed(await get('/inv/sucursales-red'), otras)),
    todo([]),
  );
  for (const x of LISTAS.filter((y) => !y.deTraspasos))
    igual(
      `Manual traspasos-red: después del recorrido, ${x.que} sin filas`,
      todo(problemasDeListaVacia(x.que, await get(x.api))),
      todo([]),
    );
  const sembrados = v.datos?.sembrados ?? {};
  const quedan = Object.fromEntries(Object.entries(sembrados).map(([e, t]) => [t.id, e]));
  igual(
    'Manual traspasos-red: después del recorrido, traspasos a sucursal: solo los sembrados',
    todo(problemasDeTraspasosFinales(await get(TRASPASOS_A_SUCURSAL), quedan)),
    todo([]),
  );
}
