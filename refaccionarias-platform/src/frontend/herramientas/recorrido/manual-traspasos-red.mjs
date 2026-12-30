// Capítulo de TRASPASOS ENTRE SUCURSALES del recorrido «manual» (IT-1332; DEC-345): las capturas de
// `docs/manual-usuario/traspasos-entre-sucursales/`. Se pide con `recorrido.mjs manual --capitulo traspasos-red`. El guion está
// en `navegador/manual-traspasos-red.mjs` (y ahí, la lista de capturas: `CAPTURAS`, y las que esperan: `ESPERAN_FICHA`).
//
// El recorrido corre con una sola sucursal y sin servidor central (paso 4 de la ficha, comprobado en el servidor):
//   - pedir a otra sucursal (`POST /inv/solicitudes-red`) y crear un traspaso a sucursal (`POST /inv/traspasos` con
//     `sucursalDestinoId`) exigen otra sucursal activa de la empresa; sin ella responden `inv.traspaso.sucursal_no_valida` y
//     `GET /inv/sucursales-red` responde vacío;
//   - la solicitud recibida, el traspaso por recibir y la existencia de otras sucursales solo los escriben los aplicadores de
//     los eventos que entrega el central (SPEC-INV-003; `SolicitudRedAplicar`, `TraspasoEntranteAplicar`,
//     `ExistenciaRedAplicar`).
// Lo que sí se alcanza son las cuatro listas, vacías. Este capítulo NO siembra nada propio: no se simula el central ni una
// segunda sucursal (la ficha lo prohíbe sin visto bueno), ni se escribe en la base. Dar de alta otra sucursal por la API
// tampoco se hace: la siembra es común a todos los capítulos de la corrida y la sucursal nueva saldría en las capturas de
// Administración. `preparar` solo LEE, con el administrador y con el almacenista que entra al guion, y comprueba antes de
// entregar que no hay otra sucursal, que las cuatro listas están vacías y que el almacenista tiene sus permisos (AC-1332-3).
//
// Guarda: `manual.mjs` exige el entorno desechable que levanta `recorrido.mjs` antes de `sembrarManual`; este capítulo la
// repite antes de tocar la API, por si se llama solo.
import { comprueba, igual, todo } from './comun.mjs';
import {
  PREFIJO_TERMINAL_DEL_RECORRIDO,
  entornoDesechable,
  exigirEntornoDesechable as exigirEnManual,
} from './manual.mjs';
import { textosDelPlan } from './sembrar-manual.mjs';
import {
  ESTADOS_DEL_GUION,
  LISTAS,
  capturasHabilitadas,
  problemasDeListaVacia,
  problemasDeSucursalesRed,
} from './navegador/manual-traspasos-red.mjs';

/**
 * Lo que este capítulo siembra o escribe en pantalla. Nada: no siembra datos propios ni escribe en ningún campo (las listas se
 * fotografían vacías). Si una ficha futura agrega datos, van aquí y la prueba los revisa con la lista de palabras prohibidas.
 */
export const TEXTOS = Object.freeze({});

/** Lo que el almacenista necesita para ver las cinco pestañas del capítulo (los trae su rol de origen). */
export const PERMISOS = Object.freeze([
  'inv.traspaso.solicitar',
  'inv.traspaso.recibir',
  'inv.existencia.consultar',
  'cat.producto.consultar',
]);

// ——— Guarda del entorno desechable (vive en `manual.mjs`; aquí se repite con el nombre del capítulo) ———

export { PREFIJO_TERMINAL_DEL_RECORRIDO, entornoDesechable };

/** Lanza si `estado` no es el entorno desechable (antes de cualquier llamada a la API). */
export const exigirEntornoDesechable = (estado) => exigirEnManual(estado, 'Manual traspasos-red');

/** Todo texto que este capítulo siembra o escribe en pantalla (con sus claves), para la regla 1 (AC-1332-1). */
export function textosDelCapitulo(textos = TEXTOS) {
  return textosDelPlan({ TEXTOS: textos });
}

// ——— Comprobación de estados por la API (AC-1332-3) ———

/** Lo que debe estar antes de entrar al navegador. `l` es lo leído por la API (ver `leerEstados`); lista de problemas. */
export function verificarEstados(l) {
  const p = [];
  const tiene = new Set((l?.permisos ?? []).map((x) => x.permiso));
  for (const x of PERMISOS) if (!tiene.has(x)) p.push(`almacenista: le falta ${x}`);
  p.push(...problemasDeSucursalesRed(l?.sucursalesRed));
  for (const x of LISTAS) p.push(...problemasDeListaVacia(x.que, l?.listas?.[x.que]));
  // Lo que deja fuera a 03: ninguna solicitud recibida de otra sucursal.
  p.push(...problemasDeListaVacia('solicitudes recibidas', l?.recibidas));
  return p;
}

/** Lee por la API lo que `verificarEstados` revisa. `tokens`: el del administrador y el del almacenista. */
export async function leerEstados(c, tokens) {
  const get = (ruta, token = tokens.almacenista) => c.exigir([200], 'GET', ruta, { token });
  const listas = {};
  for (const x of LISTAS) listas[x.que] = await get(x.api);
  return {
    permisos: (await get('/core/sesiones/permisos')).permisos ?? [],
    sucursalesRed: await get('/inv/sucursales-red'),
    listas,
    recibidas: await get('/inv/solicitudes-red?direccion=recibidas&pagina=1&tamano=1'),
  };
}

export async function preparar(c, s, { estado } = {}) {
  exigirEntornoDesechable(estado);
  const almacenista = s.usuarios?.almacenista1;
  if (!almacenista || !s.admin)
    throw new Error(
      'Manual traspasos-red: falta almacenista1 o el administrador de la siembra común',
    );
  const tokens = {
    admin: s.admin,
    almacenista: (await c.iniciarSesion(almacenista.acceso, almacenista.contrasena)).token,
  };
  const estados = await leerEstados(c, tokens);
  const problemas = verificarEstados(estados);
  if (problemas.length)
    throw new Error('Manual traspasos-red: estados no alcanzados: ' + problemas.join(' | '));
  return {
    // El guion abre su propia sesión del almacenista por la API (dentro del contenedor no está `cliente-api.mjs`).
    tokenTerminal: estado.tokenTerminal,
    almacenista: { acceso: almacenista.acceso, contrasena: almacenista.contrasena },
    estados,
  };
}

// ——— Comprobaciones del capítulo (las comunes —medida, `.txt`, palabras, correos— las hace `manual.mjs`) ———

/**
 * Lo que cada captura tomada debe mostrar (sin distinguir mayúsculas): el título de la pestaña, su botón principal o sus
 * filtros, y el mensaje de la lista vacía. Solo texto visible (títulos, etiquetas y botones).
 */
export function textosEsperados() {
  return {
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
}

export async function comprobar({ c, s, v, extra }) {
  const capturas = v.datos?.capturas ?? [];
  const esperadas = capturasHabilitadas();
  // AC-1332-1 en la corrida: exactamente las capturas habilitadas, con su carpeta y su ruta.
  const clave = (x) => `${x.carpeta}/${x.nombre} ${x.ruta}`;
  igual(
    'Manual traspasos-red: capturas tomadas (carpeta/nombre y ruta)',
    todo(capturas.map(clave).sort()),
    todo(esperadas.map(clave).sort()),
  );
  const debe = textosEsperados();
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
  igual(
    'Manual traspasos-red: estados de la preparación alcanzados',
    todo(verificarEstados(extra.estados ?? {})),
    todo([]),
  );
  const delGuion = v.datos?.estados ?? {};
  for (const e of ESTADOS_DEL_GUION)
    igual(
      `Manual traspasos-red: estado «${e}» comprobado por la API`,
      todo(delGuion[e] ?? ['no se comprobó']),
      todo([]),
    );
  // Después del recorrido, por la API: el guion no creó nada (sigue sin otra sucursal y las listas siguen vacías).
  if (!c || !s?.admin) return;
  const get = (ruta) => c.exigir([200], 'GET', ruta, { token: s.admin });
  igual(
    'Manual traspasos-red: después del recorrido, sin otra sucursal',
    todo(problemasDeSucursalesRed(await get('/inv/sucursales-red'))),
    todo([]),
  );
  for (const x of LISTAS)
    igual(
      `Manual traspasos-red: después del recorrido, ${x.que} sin filas`,
      todo(problemasDeListaVacia(x.que, await get(x.api))),
      todo([]),
    );
}
