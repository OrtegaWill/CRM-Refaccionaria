// Capítulo de TALLER del recorrido «manual» (IT-1328; DEC-345): las 21 capturas de `docs/manual-usuario/taller/`. Se pide con
// `recorrido.mjs manual --capitulo taller`. El guion está en `navegador/manual-taller.mjs` (y ahí, la lista de capturas:
// `CAPTURAS`).
//
// `preparar` parte de la siembra común (`sembrar-manual.mjs`: «Refaccionaria Sucursal Centro», el almacenista, el catálogo y
// los almacenes) y agrega por la API, con datos inventados, lo que piden los estados de la ficha: tres personas del taller con
// la copia de su rol de origen (asesor de servicio, jefe de taller y mecánico) y un segundo mecánico que queda inactivo; un
// cliente propio con crédito (no toca a los de los otros capítulos); dos tipos de unidad y tres unidades; una refacción con
// existencia y un servicio de mano de obra; técnicos y bahías (una inactiva); la vigencia del presupuesto y las garantías
// propuestas; dos órdenes por la API (la «B», recibida, y la «C», con el presupuesto presentado), y las listas de ingreso y de
// calidad del tipo de la unidad del capítulo. La orden «A» la abre el guion por la pantalla. Antes de entregar al guion
// comprueba cada estado por la API (AC-1328-3).
//
// Las órdenes B y C van en unidades de otro tipo, sin lista de ingreso: abrirlas por la API no pide respuestas. Ninguna
// captura muestra un comprobante impreso (D-T5): `comprobar` revisa que ningún texto traiga su marca provisional (AC-1328-4).
//
// Guarda: `manual.mjs` exige el entorno desechable que levanta `recorrido.mjs` antes de `sembrarManual`; este capítulo la
// repite antes de tocar la API, por si se llama solo.
import { randomUUID } from 'node:crypto';
import { comprueba, igual, todo } from './comun.mjs';
import {
  PREFIJO_TERMINAL_DEL_RECORRIDO,
  entornoDesechable,
  exigirEntornoDesechable as exigirEnManual,
} from './manual.mjs';
import { rfcConDigitoIncorrecto, telefonoInventado, textosDelPlan } from './sembrar-manual.mjs';
import { copiaDeRol, usuarioConClave } from './sembrar.mjs';
import {
  ESTADOS_DEL_GUION,
  MARCA_PROVISIONAL,
  capturasHabilitadas,
  centavosDe,
  problemasDeLaLista,
  problemasDeTecnicosYBahias,
  problemasDeUnidadLibre,
  renglones,
} from './navegador/manual-taller.mjs';

/** Textos que siembra o escribe este capítulo (todos inventados; la prueba los revisa con la lista de palabras prohibidas). */
export const TEXTOS = Object.freeze({
  personas: Object.freeze({
    asesor: Object.freeze({
      acceso: 'asesor1',
      nombre: 'Rocío Villaseñor Treviño',
      origen: 'Asesor de servicio',
    }),
    jefe: Object.freeze({
      acceso: 'jefetaller1',
      nombre: 'Arturo Quintero Galván',
      origen: 'Jefe de taller',
    }),
    mecanico: Object.freeze({
      acceso: 'mecanico1',
      nombre: 'Saúl Ledesma Cárdenas',
      origen: 'Mecánico',
      especialidades: 'Frenos y suspensión',
    }),
    mecanicoInactivo: Object.freeze({
      acceso: 'mecanico2',
      nombre: 'Iván Cordero Benítez',
      origen: 'Mecánico',
      especialidades: 'Motor y transmisión',
    }),
  }),
  bahias: Object.freeze([
    Object.freeze({ codigo: 'B1', nombre: 'Bahía uno', activa: true }),
    Object.freeze({ codigo: 'B2', nombre: 'Bahía dos', activa: true }),
    Object.freeze({ codigo: 'B3', nombre: 'Bahía de lavado', activa: false }),
  ]),
  cliente: Object.freeze({
    tipoPersona: 'moral',
    nombre: 'Distribuidora de Abarrotes La Huerta',
    rfc: rfcConDigitoIncorrecto('DAH050817A3'),
    telefono: telefonoInventado(85),
    credito: Object.freeze({ limite: 60000, diasPlazo: 30 }),
    busqueda: 'La Huerta',
  }),
  // Distintos de los que siembran Clientes (TOR, RAB, MCA) e Inventarios (TRC).
  tiposDeUnidad: Object.freeze({
    reparto: Object.freeze({ clave: 'CRP', nombre: 'Camión de reparto', medidaUso: 'kilometros' }),
    carga: Object.freeze({ clave: 'CCG', nombre: 'Camioneta de carga', medidaUso: 'kilometros' }),
  }),
  unidades: Object.freeze({
    A: Object.freeze({
      tipo: 'reparto',
      identificador: 'ECO-501',
      descripcion: 'Camión de reparto blanco con caja seca',
      lecturaUso: 128400,
    }),
    B: Object.freeze({
      tipo: 'carga',
      identificador: 'ECO-502',
      descripcion: 'Camioneta de carga gris con redilas',
      lecturaUso: 64250,
    }),
    C: Object.freeze({
      tipo: 'carga',
      identificador: 'ECO-503',
      descripcion: 'Camioneta de carga roja con caja cerrada',
      lecturaUso: 71980,
    }),
  }),
  // Precios de lista con impuesto incluido (como toda la siembra del manual).
  refaccion: Object.freeze({
    codigo: 'BAL-7710',
    nombre: 'Juego de balatas traseras para camión',
    precio: 1450,
    costo: 980,
    existencia: 6,
    cantidad: 2,
  }),
  servicio: Object.freeze({
    codigo: 'MO-FRN-01',
    nombre: 'Cambio de balatas traseras',
    precio: 850,
    descripcion: 'Cambio de balatas traseras y ajuste de frenos',
  }),
  ordenes: Object.freeze({
    B: Object.freeze({
      motivo: 'Revisión de luces y direccionales',
      sinAceptacion: 'El chofer dejó la unidad y el cliente firma al recogerla',
    }),
    C: Object.freeze({
      motivo: 'Ruido en la suspensión delantera',
      sinAceptacion: 'El cliente autorizó la recepción por teléfono',
    }),
  }),
  listas: Object.freeze({
    ingreso: Object.freeze({
      nombre: 'Revisión de ingreso de camión de reparto',
      momento: 'ingreso',
      puntos: Object.freeze([
        Object.freeze({
          texto: 'Luces delanteras y traseras',
          tipoRespuesta: 'si_no',
          obligatorio: true,
          respuesta: 'Sí',
        }),
        Object.freeze({
          texto: 'Estado de las llantas',
          tipoRespuesta: 'bien_regular_mal',
          obligatorio: true,
          respuesta: 'Regular',
        }),
        Object.freeze({
          texto: 'Nivel de aceite del motor',
          tipoRespuesta: 'bien_regular_mal',
          obligatorio: false,
          respuesta: 'Bien',
        }),
        Object.freeze({
          texto: 'Golpes o raspones a la vista',
          tipoRespuesta: 'texto',
          obligatorio: false,
          respuesta: 'Raspón en la defensa trasera',
        }),
      ]),
    }),
    calidad: Object.freeze({
      nombre: 'Revisión de salida del taller',
      momento: 'calidad',
      puntos: Object.freeze([
        Object.freeze({
          texto: 'Frenado sin ruido',
          tipoRespuesta: 'si_no',
          obligatorio: true,
          respuesta: 'Sí',
        }),
        Object.freeze({
          texto: 'Apriete de las ruedas',
          tipoRespuesta: 'bien_regular_mal',
          obligatorio: true,
          respuesta: 'Bien',
        }),
      ]),
    }),
  }),
  parametros: Object.freeze({
    'tal.presupuesto_vigencia_dias': '15',
    'tal.garantia_mano_obra_dias': '90',
    'tal.garantia_refaccion_dias': '30',
  }),
  // Lo que el guion escribe en la pantalla.
  pantalla: Object.freeze({
    motivo: 'Rechinido al frenar y frenado largo',
    sintomas: 'El pedal se va al fondo con la unidad cargada',
    lecturaIngreso: '128650',
    combustible: '3/4',
    condiciones: 'Raspón en la defensa trasera',
    pertenencia: 'Gato hidráulico y cruceta en la cabina',
    fotografia: 'frente-de-la-unidad.png',
    firmante: 'Rebeca Montaño Ruelas',
    recomendacion: Object.freeze({
      descripcion: 'Llantas delanteras con desgaste disparejo',
      gravedad: 'Baja',
      clase: 'Recomendación',
    }),
    hallazgo: Object.freeze({
      descripcion: 'Balatas traseras gastadas al límite',
      gravedad: 'Alta',
      clase: 'Necesario',
    }),
    autorizo: 'Rebeca Montaño Ruelas',
    conversado: 'Autorizó por teléfono el cambio de balatas y la mano de obra',
    minutos: '90',
    prueba: Object.freeze({
      descripcion: 'Frenado con la unidad cargada',
      medicion: 'Distancia de frenado 18 m',
    }),
    observacionesCalidad: 'Frenos sin ruido y sin vibración',
    reingreso: Object.freeze({ cantidad: '1', motivo: 'sobrante' }),
    motivoCancelacion: 'El cliente decidió llevar la unidad a su agencia',
    lecturaSalida: '128662',
    recibe: 'Óscar Peña Villalobos',
  }),
});

/** El nombre de la copia de cada rol de origen (como los de la siembra común: «Cajero de Sucursal Centro»). */
export const nombreDeRol = (origen) => `${origen} de Sucursal Centro`;

/** Lo que cada persona necesita para su parte del guion (los roles de origen del servidor los traen). */
export const PERMISOS = Object.freeze({
  asesor: Object.freeze([
    'tal.orden.abrir',
    'tal.presupuesto.elaborar',
    'tal.presupuesto.registrar_autorizacion',
    'tal.orden.entregar',
    'tal.orden.consultar_todas',
    'tal.importe.consultar',
  ]),
  jefe: Object.freeze([
    'tal.asignacion.administrar',
    'tal.calidad.liberar',
    'tal.orden.cerrar',
    'tal.orden.cancelar',
    'tal.refaccion.devolver',
    'tal.orden.consultar_todas',
    'tal.importe.consultar',
  ]),
  mecanico: Object.freeze(['tal.diagnostico.registrar', 'tal.actividad.registrar']),
  almacenista: Object.freeze(['tal.refaccion.entregar']),
});

// ——— Guarda del entorno desechable (vive en `manual.mjs`; aquí se repite con el nombre del capítulo) ———

export { PREFIJO_TERMINAL_DEL_RECORRIDO, entornoDesechable };

/** Lanza si `estado` no es el entorno desechable (antes de cualquier llamada a la API). */
export const exigirEntornoDesechable = (estado) => exigirEnManual(estado, 'Manual taller');

/** Todo texto que este capítulo siembra o escribe en pantalla (con sus claves), para la regla 1 (AC-1328-1). */
export function textosDelCapitulo(textos = TEXTOS) {
  return textosDelPlan({
    TEXTOS: textos,
    roles: [...new Set(Object.values(textos.personas).map((x) => x.origen))].map(nombreDeRol),
  });
}

/** El total del presupuesto de la orden A: la mano de obra y las refacciones, a precio de lista, en pesos. */
export const totalDelPresupuesto = (t = TEXTOS) =>
  (centavosDe(t.servicio.precio) + t.refaccion.cantidad * centavosDe(t.refaccion.precio)) / 100;

/** Los puntos de una lista como los pide la API (sin la respuesta que escribe el guion). */
const puntosDeLaApi = (l) =>
  l.puntos.map(({ texto, tipoRespuesta, obligatorio }) => ({ texto, tipoRespuesta, obligatorio }));

/** Lo que el guion necesita de una lista: sus puntos con la etiqueta de la pantalla y la respuesta que escribe. */
const listaDelGuion = (l) => ({
  nombre: l.nombre,
  momento: l.momento,
  puntos: l.puntos.map((x) => ({
    ...x,
    etiqueta: x.texto + (x.obligatorio ? ' (obligatorio)' : ''),
  })),
});

// ——— Comprobación de lo que deja la siembra (AC-1328-3) ———

/** Lo que debe estar antes de entrar al navegador. `l` es lo leído por la API (ver `leerEstados`); lista de problemas. */
export function verificarEstados(l, t = TEXTOS) {
  const p = [];
  for (const [quien, debe] of Object.entries(PERMISOS)) {
    const tiene = new Set((l.permisos?.[quien] ?? []).map((x) => x.permiso));
    for (const x of debe) if (!tiene.has(x)) p.push(`${quien}: le falta ${x}`);
  }
  p.push(
    ...problemasDeTecnicosYBahias(l.tecnicos, l.bahias, {
      tecnicos: {
        [t.personas.mecanico.nombre]: true,
        [t.personas.mecanicoInactivo.nombre]: false,
      },
      bahias: Object.fromEntries(t.bahias.map((b) => [b.codigo, b.activa])),
    }),
  );
  p.push(...problemasDeLaLista(l.listas, t.listas.ingreso));
  p.push(...problemasDeLaLista(l.listas, t.listas.calidad));
  p.push(...problemasDeUnidadLibre(l.expedienteA, t.unidades.A.identificador));
  if (l.ordenB?.estado !== 'recibida') p.push(`orden B: estado ${l.ordenB?.estado}`);
  if (!(l.ordenB?.acciones ?? []).includes('cancelar')) p.push('orden B: no admite cancelar');
  if (l.ordenC?.estado !== 'presupuestada') p.push(`orden C: estado ${l.ordenC?.estado}`);
  if (!(Number(l.existencia) >= t.refaccion.cantidad))
    p.push(`refacción ${t.refaccion.codigo}: existencia ${l.existencia}`);
  if (Number(l.credito?.limite) !== t.cliente.credito.limite)
    p.push(`crédito del cliente: límite ${l.credito?.limite}`);
  return p;
}

/** Lee por la API lo que `verificarEstados` revisa. `tokens`: el del administrador y el de cada persona. */
export async function leerEstados(c, tokens, ids) {
  const get = (ruta, token = tokens.admin) => c.exigir([200], 'GET', ruta, { token });
  const permisos = {};
  for (const quien of Object.keys(PERMISOS))
    permisos[quien] = (await get('/core/sesiones/permisos', tokens[quien])).permisos ?? [];
  const saldo = renglones(
    await get(`/inv/saldos?conceptoId=${ids.refaccion}&almacenId=${ids.almacen}`),
  )[0];
  return {
    permisos,
    tecnicos: await get('/tal/tecnicos?pagina=1&tamano=100'),
    bahias: await get('/tal/bahias?pagina=1&tamano=100'),
    listas: await get('/tal/listas-verificacion?pagina=1&tamano=200'),
    expedienteA: await get(`/tal/unidades/${ids.unidadA}/expediente?pagina=1&tamano=20`),
    ordenB: await get(`/tal/ordenes/${ids.ordenB}`),
    ordenC: await get(`/tal/ordenes/${ids.ordenC}`),
    existencia: saldo?.existencia ?? null,
    credito: await get(`/fin/creditos/${ids.cliente}`),
  };
}

// ——— Siembra del capítulo ———

/** Una escritura que puede pedir autorización (428, una o dos veces): la aprueba el administrador y se repite. */
async function conAutorizaciones(c, admin, ruta, cuerpo, esperados, motivo) {
  const clave = randomUUID();
  let actual = cuerpo;
  for (let i = 0; i < 3; i++) {
    const r = await c.llamar('POST', ruta, { token: admin, cuerpo: actual, clave });
    if (r.estado !== 428) {
      if (!esperados.includes(r.estado))
        throw new Error(`POST ${ruta} -> ${r.estado}: ${String(r.texto ?? '').slice(0, 400)}`);
      return r.cuerpo;
    }
    const solicitud = r.cuerpo?.solicitudId;
    await c.exigir([200, 201, 204], 'POST', `/core/autorizaciones/${solicitud}/aprobar`, {
      token: admin,
      cuerpo: { motivo },
    });
    actual = { ...cuerpo, autorizacionId: solicitud };
  }
  throw new Error(`POST ${ruta}: pidió autorización más de dos veces`);
}

/** Una orden abierta por la API, recibida y con el motivo de por qué no firmó. */
async function ordenRecibida(c, t, { clienteId, unidadId, motivo, sinAceptacion, ids }) {
  const orden = await c.exigir([200, 201], 'POST', '/tal/ordenes', {
    token: t,
    cuerpo: { ordenId: ids(), clienteId, unidadId, motivoIngreso: motivo },
  });
  const ruta = `/tal/ordenes/${orden.id}`;
  const version = async () => (await c.exigir([200], 'GET', ruta, { token: t })).version;
  await c.exigir([200, 201], 'POST', `${ruta}/recepcion/aceptacion`, {
    token: t,
    cuerpo: { sinAceptacionMotivo: sinAceptacion, version: await version() },
  });
  return { id: orden.id, folio: orden.folio, ruta, version };
}

export async function preparar(c, s, { estado, ids = randomUUID } = {}) {
  exigirEntornoDesechable(estado);
  const T = TEXTOS;
  const t = s.admin;
  const almacenista = s.usuarios?.almacenista1;
  if (!almacenista) throw new Error('Manual taller: falta almacenista1 de la siembra común');
  const almacenId = s.almacenId;
  const unidadMedida = Object.values(s.unidades ?? {})[0];
  if (!almacenId || !unidadMedida || !s.listaId || !s.ivaId || !s.motivos?.ENT)
    throw new Error(
      'Manual taller: faltan almacén, unidad, lista, impuesto o motivo de la siembra común',
    );

  // 1. Personas del taller: una copia por rol de origen y su usuario con contraseña propia.
  const roles = {};
  for (const origen of new Set(Object.values(T.personas).map((x) => x.origen)))
    roles[origen] = (await copiaDeRol(c, { admin: t }, origen, nombreDeRol(origen))).id;
  const personas = {};
  for (const [quien, x] of Object.entries(T.personas))
    personas[quien] = {
      ...(await usuarioConClave(c, t, s.empresaId, x.acceso, x.nombre, roles[x.origen])),
      nombre: x.nombre,
    };

  // 2. Parámetros: vigencia del presupuesto y garantías propuestas al entregar.
  for (const [codigo, valor] of Object.entries(T.parametros))
    await c.exigir([200, 201], 'PUT', `/core/parametros/${codigo}`, {
      token: t,
      cuerpo: { nivel: 'empresa', valor },
    });

  // 3. El cliente del capítulo, con crédito; dos tipos de unidad y las tres unidades.
  const { credito, busqueda: _b, rfc, ...cliente } = T.cliente;
  const alta = await c.exigir([201], 'POST', '/ter/terceros', {
    token: t,
    cuerpo: { ...cliente, identificadorFiscal: rfc, roles: ['cliente'], confirmaDistinto: true },
  });
  await c.exigir([200, 201], 'PUT', `/fin/creditos/${alta.id}`, {
    token: t,
    cuerpo: { ...credito },
  });
  const tipos = {};
  for (const [k, x] of Object.entries(T.tiposDeUnidad))
    tipos[k] = (
      await c.exigir([201], 'POST', '/ter/tipos-unidad', { token: t, cuerpo: { ...x } })
    ).id;
  const unidades = {};
  for (const [k, { tipo, ...x }] of Object.entries(T.unidades))
    unidades[k] = {
      id: (
        await c.exigir([201], 'POST', '/ter/unidades', {
          token: t,
          cuerpo: {
            tipoUnidadId: tipos[tipo],
            ...x,
            medidaUso: T.tiposDeUnidad[tipo].medidaUso,
            propietarioId: alta.id,
          },
        })
      ).id,
      identificador: x.identificador,
    };

  // 4. La refacción (con existencia en el almacén de venta) y el servicio de mano de obra.
  const concepto = async (tipo, x) => {
    const y = await c.exigir([201], 'POST', '/cat/conceptos', {
      token: t,
      cuerpo: {
        tipo,
        codigo: x.codigo,
        nombre: x.nombre,
        unidadMedidaId: unidadMedida,
        impuestoIds: [s.ivaId],
      },
    });
    await c.exigir([201], 'POST', '/cat/precios', {
      token: t,
      cuerpo: { conceptoId: y.id, listaPrecioId: s.listaId, importe: x.precio },
    });
    return y.id;
  };
  const refaccion = await concepto('producto', T.refaccion);
  await c.exigir([201], 'POST', '/inv/movimientos', {
    token: t,
    cuerpo: {
      tipo: 'entrada_ajuste',
      conceptoId: refaccion,
      almacenId,
      cantidad: T.refaccion.existencia,
      costoUnitario: T.refaccion.costo,
      motivoId: s.motivos.ENT,
      observaciones: 'Existencia inicial de la sucursal',
    },
  });
  await concepto('servicio', T.servicio);

  // 5. Técnicos (el segundo, inactivo) y bahías (la tercera, inactiva).
  for (const quien of ['mecanico', 'mecanicoInactivo']) {
    const x = await c.exigir([201], 'POST', '/tal/tecnicos', {
      token: t,
      cuerpo: { usuarioId: personas[quien].id, especialidades: T.personas[quien].especialidades },
    });
    if (quien === 'mecanicoInactivo')
      await c.exigir([200], 'PUT', `/tal/tecnicos/${x.id}`, {
        token: t,
        cuerpo: { activo: false, version: x.version },
      });
  }
  for (const b of T.bahias) {
    const x = await c.exigir([201], 'POST', '/tal/bahias', {
      token: t,
      cuerpo: { codigo: b.codigo, nombre: b.nombre },
    });
    if (!b.activa)
      await c.exigir([200], 'PUT', `/tal/bahias/${x.id}`, {
        token: t,
        cuerpo: { activa: false, version: x.version },
      });
  }

  // 6. Las órdenes B (recibida) y C (presupuesto presentado), antes de las listas y en unidades de otro tipo.
  const B = await ordenRecibida(c, t, {
    clienteId: alta.id,
    unidadId: unidades.B.id,
    motivo: T.ordenes.B.motivo,
    sinAceptacion: T.ordenes.B.sinAceptacion,
    ids,
  });
  const C = await ordenRecibida(c, t, {
    clienteId: alta.id,
    unidadId: unidades.C.id,
    motivo: T.ordenes.C.motivo,
    sinAceptacion: T.ordenes.C.sinAceptacion,
    ids,
  });
  const borrador = await c.exigir([200, 201], 'POST', `${C.ruta}/presupuestos`, {
    token: t,
    cuerpo: { presupuestoId: ids(), esComplementario: false, version: await C.version() },
  });
  const conLinea = await c.exigir([200, 201], 'POST', `${C.ruta}/lineas`, {
    token: t,
    cuerpo: {
      lineaId: ids(),
      tipo: 'refaccion',
      conceptoId: refaccion,
      cantidad: 1,
      almacenId,
      version: await C.version(),
    },
  });
  await conAutorizaciones(
    c,
    t,
    `${C.ruta}/presupuestos/${borrador.version}/enviar`,
    { totalEsperado: conLinea.total, version: await C.version() },
    [200, 201],
    'Revisado por la gerencia',
  );

  // 7. Las listas de ingreso y de calidad del tipo de la unidad del capítulo.
  for (const l of [T.listas.ingreso, T.listas.calidad])
    await c.exigir([201], 'POST', '/tal/listas-verificacion', {
      token: t,
      cuerpo: {
        nombre: l.nombre,
        momento: l.momento,
        tipoUnidadId: tipos.reparto,
        activa: true,
        puntos: puntosDeLaApi(l),
      },
    });

  // 8. AC-1328-3: cada estado, por la API, antes de fotografiar.
  const sesion = async (u) => (await c.iniciarSesion(u.acceso, u.contrasena)).token;
  const tokens = {
    admin: t,
    asesor: await sesion(personas.asesor),
    jefe: await sesion(personas.jefe),
    mecanico: await sesion(personas.mecanico),
    almacenista: await sesion(almacenista),
  };
  const estados = await leerEstados(c, tokens, {
    refaccion,
    almacen: almacenId,
    unidadA: unidades.A.id,
    ordenB: B.id,
    ordenC: C.id,
    cliente: alta.id,
  });
  const problemas = verificarEstados(estados);
  if (problemas.length)
    throw new Error('Manual taller: estados no alcanzados: ' + problemas.join(' | '));

  const persona = (u) => ({ acceso: u.acceso, contrasena: u.contrasena, nombre: u.nombre });
  const bahia = T.bahias[0];
  return {
    // El guion abre su propia sesión del jefe por la API (dentro del contenedor no está `cliente-api.mjs`).
    tokenTerminal: estado.tokenTerminal,
    personas: {
      asesor: persona(personas.asesor),
      jefe: persona(personas.jefe),
      mecanico: persona(personas.mecanico),
      almacenista: persona(almacenista),
    },
    cliente: { id: alta.id, nombre: T.cliente.nombre, busqueda: T.cliente.busqueda },
    unidades,
    ordenes: { B: { id: B.id, folio: B.folio }, C: { id: C.id, folio: C.folio } },
    refaccion: { id: refaccion, codigo: T.refaccion.codigo, cantidad: T.refaccion.cantidad },
    servicio: {
      codigo: T.servicio.codigo,
      nombre: T.servicio.nombre,
      descripcion: T.servicio.descripcion,
    },
    tecnicos: { activo: T.personas.mecanico.nombre, inactivo: T.personas.mecanicoInactivo.nombre },
    bahia: {
      codigo: bahia.codigo,
      nombre: bahia.nombre,
      etiqueta: `${bahia.codigo} · ${bahia.nombre}`,
    },
    bahias: T.bahias.map((b) => ({ ...b })),
    esperado: {
      tecnicos: {
        [T.personas.mecanico.nombre]: true,
        [T.personas.mecanicoInactivo.nombre]: false,
      },
      bahias: Object.fromEntries(T.bahias.map((b) => [b.codigo, b.activa])),
    },
    listas: { ingreso: listaDelGuion(T.listas.ingreso), calidad: listaDelGuion(T.listas.calidad) },
    textos: { ...T.pantalla },
    totales: { presupuesto: totalDelPresupuesto() },
    estados,
  };
}

// ——— Comprobaciones del capítulo (las comunes —medida, `.txt`, palabras, correos— las hace `manual.mjs`) ———

/**
 * Lo que cada captura debe mostrar (sin distinguir mayúsculas). Solo texto visible: lo escrito en un campo y el nombre de un
 * selector segmentado (su `aria-label`) no salen en `innerText`, así que se esperan títulos, etiquetas, botones y lo ya
 * guardado. `folio` es el de la orden A (lo anota el guion).
 */
export function textosEsperados(extra, folio) {
  const X = extra.textos ?? {};
  const B = extra.ordenes?.B?.folio;
  const C = extra.ordenes?.C?.folio;
  return {
    '01-recibir-unidad-cliente': [
      'Cliente y unidad',
      extra.cliente?.nombre,
      extra.unidades?.A?.identificador,
    ],
    '02-recibir-unidad-lista': [
      'Lista de verificación',
      ...(extra.listas?.ingreso?.puntos ?? [undefined]).map((x) => x?.etiqueta),
    ],
    '03-recibir-unidad-firma': ['Aceptación del cliente', 'Firma en pantalla', 'Usar esta firma'],
    '04-orden-diagnostico': [
      `Orden ${folio}`,
      'Hallazgo nuevo',
      'Qué se encontró',
      'Guardar hallazgo',
      X.recomendacion?.descripcion,
    ],
    '05-orden-presupuesto': [
      `Orden ${folio}`,
      extra.servicio?.codigo,
      extra.refaccion?.codigo,
      'Presentar al cliente por',
    ],
    '06-autorizacion-del-cliente': [
      `Orden ${folio}`,
      'Total autorizado',
      'Registrar la decisión del cliente',
    ],
    '07-asignacion': [`Orden ${folio}`, 'Asignación', 'Actividades', extra.tecnicos?.activo],
    '08-mis-trabajos': ['Mis trabajos', `Orden ${folio}`, 'Tiempo trabajado', 'Pausar'],
    '09-orden-trabajo-refacciones': [
      `Orden ${folio}`,
      extra.refaccion?.codigo,
      'Surtido solicitado al almacén.',
    ],
    '10-surtido': ['Surtido del taller', `Orden ${folio}`, extra.refaccion?.codigo],
    '11-control-de-calidad': [
      `Orden ${folio}`,
      extra.listas?.calidad?.nombre,
      ...(extra.listas?.calidad?.puntos ?? [undefined]).map((x) => x?.texto),
      'Agregar prueba',
      'Pasa',
    ],
    '12-cierre': [`Orden ${folio}`, 'Condiciones de cierre', 'Qué se cobra', 'Cumple'],
    '13-entrega': [`Orden ${folio}`, 'A crédito', 'Firma capturada.', 'Entregar la unidad'],
    '14-cancelar-orden': [
      `Orden ${B}`,
      'Motivo de la cancelación',
      'Se sueltan las reservas. Lo entregado se devuelve o se clasifica antes.',
    ],
    '15-reingreso': [
      `Orden ${folio}`,
      'Reingresar una pieza',
      'Por qué regresa',
      'Cómo viene la pieza',
    ],
    '16-tablero': ['Tablero', 'Órdenes abiertas', folio, B, C],
    '17-ordenes': ['Órdenes de servicio', folio, B, C, extra.cliente?.nombre],
    '18-expediente': [
      'Expediente de la unidad',
      'Garantías',
      'Recomendaciones pendientes',
      'Historial de órdenes',
      X.recomendacion?.descripcion,
      folio,
    ],
    '19-tecnicos-bahias': [
      'Técnicos y bahías',
      extra.tecnicos?.activo,
      extra.tecnicos?.inactivo,
      ...(extra.bahias ?? [undefined]).map((b) => b?.nombre),
      'Inactiva',
    ],
    '20-configuracion': [
      'Configuración del taller',
      extra.listas?.ingreso?.nombre,
      extra.listas?.calidad?.nombre,
      'Campos obligatorios de la recepción',
    ],
    '21-orden-recepcion': [`Orden ${folio}`, 'Motivo de ingreso', X.motivo, 'Aceptó', X.firmante],
  };
}

export async function comprobar({ c, s, v, extra }) {
  const capturas = v.datos?.capturas ?? [];
  const esperadas = capturasHabilitadas();
  // AC-1328-1 en la corrida: exactamente las capturas habilitadas, con su carpeta y su ruta.
  const clave = (x) => `${x.carpeta}/${x.nombre} ${x.ruta}`;
  igual(
    'Manual taller: capturas tomadas (carpeta/nombre y ruta)',
    todo(capturas.map(clave).sort()),
    todo(esperadas.map(clave).sort()),
  );
  const A = v.datos?.ordenes?.A ?? {};
  const debe = textosEsperados(extra, A.folio);
  for (const x of capturas) {
    const texto = String(x.texto ?? '').toLocaleLowerCase('es');
    const faltan = (debe[x.nombre] ?? []).filter(
      (t) => !t || !texto.includes(String(t).toLocaleLowerCase('es')),
    );
    comprueba(
      `Manual taller · ${x.carpeta}/${x.nombre}: muestra lo que pide la ficha`,
      faltan.length === 0,
      todo(faltan),
    );
    // AC-1328-4: ningún comprobante con su marca provisional a la vista.
    comprueba(
      `Manual taller · ${x.carpeta}/${x.nombre}: sin la marca provisional del comprobante`,
      !texto.includes(MARCA_PROVISIONAL.toLocaleLowerCase('es')),
    );
  }
  // AC-1328-3: lo comprobado antes de fotografiar (en `preparar` y en el guion).
  igual(
    'Manual taller: estados de la siembra alcanzados',
    todo(verificarEstados(extra.estados ?? {})),
    todo([]),
  );
  const delGuion = v.datos?.estados ?? {};
  for (const e of ESTADOS_DEL_GUION)
    igual(
      `Manual taller: estado «${e}» comprobado por la API`,
      todo(delGuion[e] ?? ['no se comprobó']),
      todo([]),
    );
  // Después del recorrido, por la API: la orden A entregada con su pieza consumida (el reingreso no se registró) y la B sin
  // cancelar (la cancelación tampoco).
  comprueba('Manual taller: el guion anotó la orden A', Boolean(A.id), todo(A));
  if (!A.id || !c || !s?.admin) return;
  const get = (ruta) => c.exigir([200], 'GET', ruta, { token: s.admin });
  igual(
    'Manual taller: la orden A quedó entregada',
    todo((await get(`/tal/ordenes/${A.id}`)).estado),
    todo('entregada'),
  );
  const linea = renglones(await get(`/tal/ordenes/${A.id}/lineas`)).find(
    (l) => l.codigo === extra.refaccion?.codigo,
  );
  igual(
    'Manual taller: la refacción de la orden A sigue consumida (el reingreso no se registró)',
    todo(Number(linea?.consumida)),
    todo(extra.refaccion?.cantidad),
  );
  igual(
    'Manual taller: la orden B sigue recibida (la cancelación no se registró)',
    todo((await get(`/tal/ordenes/${extra.ordenes?.B?.id}`)).estado),
    todo('recibida'),
  );
}
