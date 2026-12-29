// RECORRIDO DEL REDISEÑO 2026-12 (prototipo aprobado): Caja, Ventas, Existencias, Compras, Catálogo, Crédito, Clientes, Seguimiento, Reportes, Administración y Taller, cada pantalla en
// computadora y en celular. El guion (`navegador/rediseno.mjs`) solo mira y usa filtros; aquí se comprueban las reglas del
// rediseño que pidió el dueño:
//   - ninguna pantalla se pierde: las que no son pestaña están en «Más opciones» y todas abren;
//   - las pestañas son las del prototipo y en su orden;
//   - los filtros responden y los combos de estado pueden volver a «Todos»; al volver, la lista queda como estaba;
//   - toda fecha se escribe o se elige en el calendario, y una fecha imposible se rechaza junto al campo;
//   - tablas con encabezado fijo, paginación compacta (Primero, Anterior, Siguiente, Último) y «Ver 50 filas»;
//   - botones con su contenido centrado, ninguno tapado ni fuera de la pantalla, sin desplazamiento lateral;
//   - los controles que había antes del rediseño siguen ahí (inventario mínimo por pantalla).
import { banderasDeLaCopia } from './banderas-recorrido.mjs';
import { comprueba, igual, limpieza, todo } from './comun.mjs';
import { usuarioConRol } from './sembrar.mjs';

/** Prefijos de permiso de los módulos que se recorren (más terceros, para los combos de cliente y proveedor). */
// `core.` y `syn.`: Cajas pide `core.sucursal.administrar`; sin ellos el recorrido real no la ve.
const MODULOS = [
  'pos.',
  'ven.',
  'inv.',
  'com.',
  'cat.',
  'aut.',
  'ter.',
  'fin.',
  'crm.',
  'rep.',
  'core.',
  'syn.',
  'tal.',
  // IT-1035: Fiscal en Administración (Configuración fiscal, Factura global, Cola y pendientes); el recorrido solo mira.
  'fis.',
];

/**
 * Lo que debe haber en cada sección: las pestañas del prototipo, en orden (solo las que la persona puede ver), y todas las
 * pantallas que deben seguir abriendo, sean pestaña o estén en «Más opciones». Las que dependen de una bandera apagada en
 * el recorrido (facturación) no se exigen.
 */
export const ESPERADO = {
  Caja: {
    pestanas: ['Mi turno', 'Pendientes de cobro', 'Turnos', 'Cajas'],
    pantallas: ['Mi turno', 'Pendientes de cobro', 'Turnos', 'Cajas'],
  },
  Ventas: {
    pestanas: ['Documentos', 'Cotizaciones', 'Devoluciones', 'Facturas'],
    pantallas: [
      'Documentos',
      'Cotizaciones',
      'Anticipos',
      'Devoluciones',
      'En espera',
      'Reglas de descuento',
    ],
    indicadores: ['documentos'],
  },
  Existencias: {
    pestanas: ['Existencias', 'Ajustes y mermas', 'Traspasos', 'Conteos', 'Resurtido'],
    pantallas: [
      'Existencias',
      'Verificación de saldos',
      'Reservas',
      'Negativos pendientes',
      'Valuación',
      'Almacenes',
      'Existencia inicial',
      'Conteos',
      'Ajustes y mermas',
      'Traspasos',
      'Solicitudes a sucursales',
      'Traspasos a sucursal',
      'Traspasos por recibir',
      'Seguimiento de traspasos a sucursal',
      'Existencia en otras sucursales',
      'Mínimos y máximos',
      'Resurtido',
      'Sin movimiento',
    ],
    indicadores: ['saldos'],
  },
  Compras: {
    pestanas: ['Compras', 'Sugerencia de compra', 'Órdenes de compra', 'Comparar cotizaciones'],
    pantallas: [
      'Compras',
      'Sugerencia de compra',
      'Requisiciones',
      'Órdenes de compra',
      'Cotizaciones de proveedor',
      'Comparar cotizaciones',
      'Documentos del proveedor',
      'Productos por proveedor',
      'Historial de costos',
    ],
    indicadores: ['directas'],
  },
  Catálogo: {
    pestanas: ['Conceptos', 'Partes por vehículo', 'Listas de precios', 'Importación'],
    pantallas: [
      'Conceptos',
      'Clasificaciones',
      'Impuestos',
      'Margen mínimo',
      'Listas de precios',
      'Precios',
      'Política por sucursal',
      'Precios de sucursal',
      'Importación',
      'Buscar partes',
      'Partes por vehículo',
      'Aplicaciones',
      'Referencias cruzadas',
      'Vínculos y números alternos',
      'Versiones del catálogo',
    ],
    indicadores: ['conceptos'],
  },
  Crédito: {
    pestanas: ['Por cobrar', 'Crédito de clientes', 'Por pagar', 'Abonos'],
    pantallas: [
      'Crédito de clientes',
      'Por cobrar',
      'Por pagar',
      'Pagos a proveedores',
      'Saldos a favor de proveedores',
      'Estado de cuenta de proveedores',
      'Estado de cuenta',
      'Abonos',
      'Saldos a favor',
      'Saldos iniciales',
    ],
    indicadores: ['por-cobrar'],
  },
  Clientes: {
    pestanas: ['Terceros', 'Unidades', 'Consumos por unidad'],
    pantallas: ['Terceros', 'Unidades', 'Clasificaciones', 'Importación', 'Consumos por unidad'],
    indicadores: ['terceros'],
  },
  Seguimiento: {
    pestanas: ['Por seguir', 'Mis tareas', 'Oportunidades', 'Embudo'],
    pantallas: [
      'Mis tareas',
      'Por seguir',
      'Prospectos',
      'Oportunidades',
      'Embudo',
      'Segmentos',
      'Etapas',
      'Equipo',
      'Indicadores',
    ],
    indicadores: ['cotizaciones', 'tareas'],
  },
  // Diseño 2026-12: la lista de reportes en un panel de fichas; cada reporte abre su pantalla común.
  Reportes: {
    pantallas: ['Ventas por periodo', 'Más vendidos', 'Existencias y valuación'],
  },
  Administración: {
    pestanas: ['Usuarios', 'PCs', 'Autorizaciones', 'Bitácora'],
    pantallas: [
      'Usuarios',
      'Roles',
      'Sucursales y empresa',
      'Autorizaciones',
      'Bitácora',
      'Parámetros',
      'Catálogos',
      'Series de folios',
      'Módulos',
      'Licencia',
      'Versiones en espera',
    ],
    // Diseño 2026-12 (pedido de Will): Fiscal también, aunque su bandera siga apagada en producción.
    pantallasConBandera: ['Configuración fiscal', 'Factura global', 'Cola y pendientes'],
    indicadores: ['usuarios'],
  },
  // Diseño 2026-12 (pedido de Will): Taller también, aunque su bandera siga apagada en producción.
  Taller: {
    soloConBandera: true,
    pestanas: ['Tablero', 'Órdenes', 'Técnicos y bahías', 'Surtido'],
    pantallas: [
      'Tablero',
      'Órdenes',
      'Mis trabajos',
      'Recibir unidad',
      'Surtido',
      'Técnicos y bahías',
      'Configuración',
    ],
    indicadores: ['tablero'],
  },
};

/**
 * Inventario mínimo: controles que ya había antes del rediseño (guion corrido sobre `main` antes del PR 637 y sobre el
 * rediseño con los mismos datos) y que no dependen de los datos ni del estado del turno. Renombrados a propósito: la casilla
 * «Incluir inactivos» de Conceptos es el filtro «Estado» [Activos|Inactivos|Todos] (IT-870); las fechas sueltas son
 * campos de fecha con calendario; el cuadro
 * de texto aparte para buscar cliente o proveedor es ahora el combo que se escribe (pedido del dueño).
 */
export const CONTROLES = {
  Ventas: {
    documentos: [
      'fecha:Desde (AAAA-MM-DD)',
      'fecha:Hasta (AAAA-MM-DD)',
      'boton:Hoy',
      'boton:Ayer',
      'boton:Esta semana',
      'boton:Este mes',
    ],
    cotizaciones: [
      'selector:Cliente',
      'selector:Estado',
      'fecha:Desde (AAAA-MM-DD)',
      'fecha:Hasta (AAAA-MM-DD)',
    ],
    devoluciones: ['fecha:Desde (AAAA-MM-DD)', 'fecha:Hasta (AAAA-MM-DD)'],
    reglas: ['selector:Tipo de regla'],
  },
  Existencias: {
    saldos: ['selector:Almacén'],
    ajustes: ['selector:Estado', 'selector:Clase', 'selector:Almacén'],
    traspasos: ['selector:Estado', 'selector:Origen', 'selector:Destino'],
    conteos: ['selector:Almacén', 'selector:Estado'],
    resurtido: ['selector:Almacén'],
    reservas: ['selector:Almacén'],
    negativos: ['selector:Almacén'],
    valuacion: ['selector:Almacén', 'fecha:Fecha (AAAA-MM-DD)'],
    'traspasos-red': ['selector:Estado'],
    'recepcion-red': ['selector:Estado'],
    'cierre-red': ['selector:Estado'],
    minimos: ['selector:Almacén'],
  },
  Compras: {
    directas: ['selector:Estado'],
    sugerencia: ['selector:Almacén'],
    ordenes: ['selector:Estado'],
    requisiciones: ['selector:Estado'],
    'documentos-proveedor': ['selector:Tipo', 'selector:Estado'],
    'productos-proveedor': ['selector:Proveedor', 'selector:Estado'],
    costos: ['selector:Proveedor', 'fecha:Desde (AAAA-MM-DD)', 'fecha:Hasta (AAAA-MM-DD)'],
  },
  Crédito: {
    'por-cobrar': ['selector:Cliente', 'selector:Estado'],
    'por-pagar': [
      'selector:Proveedor',
      'selector:Estado',
      'fecha:Vence hasta (AAAA-MM-DD)',
      'fecha:Programado hasta (AAAA-MM-DD)',
    ],
    'pagos-proveedor': [
      'selector:Proveedor',
      'fecha:Desde (AAAA-MM-DD)',
      'fecha:Hasta (AAAA-MM-DD)',
    ],
    'saldos-favor-proveedor': ['selector:Proveedor'],
    'estado-cuenta-proveedor': [
      'selector:Proveedor',
      'fecha:Desde (AAAA-MM-DD, opcional)',
      'fecha:Hasta (AAAA-MM-DD, opcional)',
    ],
    'estado-cuenta': [
      'selector:Cliente',
      'fecha:Desde (AAAA-MM-DD, opcional)',
      'fecha:Hasta (AAAA-MM-DD, opcional)',
    ],
    abonos: ['selector:Cliente'],
    'saldos-favor': ['selector:Cliente'],
  },
  Clientes: {
    terceros: [
      'segmentado:Filtrar por rol [Todos|Clientes|Proveedores|Prospectos]',
      'busqueda:Nombre, identificador fiscal o teléfono',
      'casilla:Solo incompletos',
      'boton:Importar clientes y proveedores',
      'boton:Nuevo tercero',
    ],
    unidades: [
      'segmentado:Estado de la unidad [Activas|De baja|Todas]',
      'busqueda:Identificador o descripción',
      'boton:Nueva unidad',
    ],
    consumos: [
      'selector:Cliente',
      'selector:Unidad (opcional)',
      'fecha:Desde (AAAA-MM-DD)',
      'fecha:Hasta (AAAA-MM-DD)',
    ],
    clasificaciones: ['segmentado:Qué administrar [Clasificaciones de clientes|Tipos de unidad]'],
    importacion: ['boton:Descargar plantilla', 'boton:Simular', 'boton:Aplicar'],
  },
  Seguimiento: {
    cotizaciones: ['segmentado:Vista de documentos [Abiertos|Por vencer|Vencidos|Todos]'],
    tareas: ['segmentado:Estado de las tareas [Abiertas|Cerradas|Todas]', 'boton:Nueva tarea'],
    oportunidades: [
      'segmentado:Estado de las oportunidades [Abiertas|Ganadas|Perdidas|Todas]',
      'boton:Nueva oportunidad',
    ],
    prospectos: [
      'segmentado:Estado de los prospectos [Todos|Sin convertir|Convertidos]',
      'boton:Nuevo prospecto',
    ],
    segmentos: ['boton:Nuevo segmento'],
    etapas: ['boton:Nueva etapa'],
    equipo: ['selector:Responsable', 'casilla:Sin responsable activo', 'boton:Nueva tarea'],
    indicadores: ['fecha:Desde (AAAA-MM-DD)', 'fecha:Hasta (AAAA-MM-DD)', 'boton:Consultar'],
  },
  Catálogo: {
    conceptos: ['segmentado:Estado [Activos|Inactivos|Todos]'],
    precios: ['selector:Lista de precios'],
    'politicas-sucursal': ['selector:Lista de precios'],
    'precios-sucursal': ['selector:Lista de precios'],
  },
  Reportes: {
    ventas: [
      'fecha:Desde *',
      'fecha:Hasta *',
      'selector:Agrupar por',
      'boton:Todos los reportes',
      'boton:Mis exportaciones',
      'boton:Consultar',
    ],
  },
  Administración: {
    usuarios: [
      'busqueda:Buscar por nombre o acceso',
      'segmentado:Filtrar por estado [Todos|Activos|Bloqueados|Desactivados]',
      'boton:Nuevo usuario',
    ],
    autorizaciones: ['selector:Estado'],
    bitacora: ['campo:Entidad', 'campo:Acción', 'boton:Consultar'],
    parametros: ['selector:Módulo'],
    catalogos: ['segmentado:Mostrar [Todos|Activos|Inactivos]'],
  },
  Taller: {
    tablero: ['selector:Técnico', 'selector:Bahía', 'casilla:Solo retrasadas'],
    ordenes: ['busqueda:Folio, cliente, placa o número de serie', 'boton:Recibir unidad'],
  },
};

/** Selectores que no son de estado aunque se parezcan (dirección del traspaso, a quién se le pidió). */
const NO_ES_ESTADO = /^Tipo$/;

/**
 * Pedido de Will (2026-12-23): todo filtro debe poder volver a «Todos». Estos combos y opciones no son filtros sino lo
 * que la pantalla consulta (un cliente, un producto, una lista que ver), así que no llevan «Todos». La clave es
 * `ruta|etiqueta`.
 */
const NO_SON_FILTRO = new Set([
  // Administración > Catálogos: elige qué catálogo se administra, no filtra.
  'catalogos|Catálogo',
  // Configuración fiscal > Proveedor de timbrado: el ambiente cuya llave se guarda, no un filtro.
  'fiscal|Ambiente',
  // Caja > Mi turno: el combo «Caja» es del formulario «Abrir turno» (obligatorio), no un filtro.
  'turno|Caja',
  'apertura|Almacén de la existencia inicial',
  'solicitudes-red|Tipo',
  'existencia-red|Producto',
  'comparacion|Requisición',
  'comparacion|Comparar',
  'vehiculos|Marca',
  'buscar|Lista de precios',
  'vinculos|Producto',
  'clasificaciones|Clasificación',
  'clasificaciones|Qué administrar',
  'precios-sucursal|Vista',
  'clientes|Cliente',
  'estado-cuenta|Cliente',
  'estado-cuenta-proveedor|Proveedor',
  'consumos|Cliente',
]);

/** En Reportes, cómo se agrupa u ordena no es un filtro: siempre lleva un valor. */
const NO_SON_FILTRO_EN_REPORTES = /^(Agrupar por|Ordenar por)$/;

/**
 * Filtros a los que no se les puede dar «Todos» solo en la pantalla: el servidor, sin estado, devuelve uno solo (por
 * ejemplo las activas) y no tiene cómo pedir todos. Vacío desde IT-870: el servidor ya acepta `todos` (PR 687) y las
 * ocho pantallas que estaban aquí ya tienen su opción.
 */
const TODOS_PIDE_SERVIDOR = new Set();
const TODOS_SEG = /^(Tod[oa]s\b|Cualquier)/;

/** ¿Este combo (`ruta|etiqueta`) es un filtro que debe poder volver a «Todos»? */
export const pideTodos = (clave) => !NO_SON_FILTRO.has(clave) && !TODOS_PIDE_SERVIDOR.has(clave);

export async function preparar(c, s) {
  // Una persona con todos los permisos de los módulos recorridos: ve cada pantalla y cada filtro.
  const catalogo = await c.exigir([200], 'GET', '/core/permisos', { token: s.admin });
  const permisos = (catalogo.datos ?? catalogo)
    .map((x) => x.codigo)
    .filter((k) => MODULOS.some((m) => k.startsWith(m)));
  const persona = await usuarioConRol(
    c,
    s.admin,
    s.empresaId,
    'rediseno',
    'Prueba del rediseño',
    permisos,
  );
  return { persona: { acceso: persona.acceso, contrasena: persona.contrasena } };
}

const nombres = (l) => l.map((x) => x.titulo);

/**
 * IT-1035: con `fis` encendida, Configuración fiscal se abre en una instalación sin nada fiscal capturado (el recorrido solo mira,
 * DEC-295: no captura emisor ni carga catálogos). Ese es un estado legítimo del producto y la pantalla lo muestra como aviso:
 * `GET /fis/emisor` y `GET /fis/sucursal` dan 404 («todavía no se captura», `seccion-emisor.ts`) y `GET /fis/catalogos` da 422
 * («Los catálogos del SAT no están cargados», aviso `data-error-catalogos` en `configuracion-fiscal.ts`). Solo esas tres
 * peticiones exactas, de la persona del recorrido, y solo con `fis` encendida; cualquier otro 404 o error de consola sigue fallando.
 */
const SIN_CAPTURAR_404 = new Set(['/api/v1/fis/emisor', '/api/v1/fis/sucursal']);
const SIN_CATALOGOS_422 = '/api/v1/fis/catalogos';
const esDelRecorrido = (x) => /^rediseno-(escritorio|celular)$/.test(x.quien ?? '');
export function sinLoFiscalSinCapturar(v) {
  const esperados = [];
  const aparte = (l, esperado) =>
    (l ?? []).filter((x) => {
      if (!esDelRecorrido(x) || !esperado(x)) return true;
      esperados.push(x);
      return false;
    });
  return {
    v: {
      ...v,
      respuestas404: aparte(v.respuestas404, (x) => SIN_CAPTURAR_404.has(x.url)),
      consola: aparte(
        v.consola,
        (x) => x.url === SIN_CATALOGOS_422 && /\b422 \(Unprocessable Entity\)/.test(x.texto ?? ''),
      ),
    },
    esperados,
  };
}

export async function comprobar({ v: observado }) {
  // Con la copia reutilizada (`--reusar-web` sin recompilar) no se sabe con qué se compiló: se mira si Fiscal apareció.
  const copia = banderasDeLaCopia();
  const r = observado.datos.rediseno ?? {};
  const conFis =
    copia?.fis ??
    Object.values(r).some((pv) =>
      [...(pv?.Administración?.visibles ?? []), ...(pv?.Administración?.mas ?? [])].some(
        (x) => x.titulo === 'Configuración fiscal',
      ),
    );
  comprueba(
    `rediseño: la copia ${conFis ? 'enciende' : 'no enciende'} \`fis\``,
    true,
    copia ? 'banderas de la copia de esta corrida' : 'copia reutilizada: deducido de lo recorrido',
  );
  const { v, esperados } = conFis
    ? sinLoFiscalSinCapturar(observado)
    : { v: observado, esperados: [] };
  for (const vista of ['escritorio', 'celular']) {
    const pv = r[vista] ?? {};
    for (const [seccion, esp] of Object.entries(ESPERADO)) {
      const s = pv[seccion];
      const e = `${vista} ${seccion}`;
      comprueba(`${e}: el guion la recorrió`, Boolean(s));
      if (!s) continue;
      // Taller está detrás de su bandera: apagada, la sección es la pantalla pendiente y no hay nada más que revisar.
      if (s.ausente) {
        comprueba(`${e}: apagada por su bandera (pantalla pendiente)`, esp.soloConBandera === true);
        continue;
      }
      const visibles = nombres(s.visibles);
      const todas = [...visibles, ...nombres(s.mas)];
      // Ninguna pantalla se pierde: las que no son pestaña están en «Más opciones».
      for (const t of esp.pantallas)
        comprueba(
          `${e}: «${t}» está como pestaña o en «Más opciones»`,
          todas.includes(t),
          todo(todas),
        );
      // IT-1035: pedido solo, `rediseno` enciende `fis` en su copia (banderas-recorrido.mjs): entonces las pantallas de Fiscal
      // en Administración se exigen todas, sin mirar si alguna apareció. En `todos` la copia la trae apagada y no existen.
      const conBandera = conFis ? (esp.pantallasConBandera ?? []) : [];
      for (const t of conBandera)
        comprueba(
          `${e}: «${t}» (con su bandera) está como pestaña o en «Más opciones»`,
          todas.includes(t),
          todo(todas),
        );
      // Las pestañas son las del prototipo, en su orden (las que esta persona puede ver).
      // Reportes no tiene pestañas: su lista son fichas que trae el servidor.
      if (esp.pestanas) {
        const deberian = esp.pestanas.filter((t) => todas.includes(t));
        igual(
          `${e}: pestañas del prototipo y en su orden`,
          visibles.join(' | '),
          deberian.join(' | '),
        );
      }
      const tapadas = (s.mas ?? []).filter((x) => x.tapada === true).map((x) => x.titulo);
      igual(`${e}: ninguna opción de «Más opciones» queda tapada`, tapadas.join(', '), '');

      for (const [ruta, x] of Object.entries(s.pantallas)) {
        const d = `${e} > ${x.titulo}`;
        comprueba(`${d}: abre`, !x.error, x.error ?? '');
        if (x.error) continue;
        igual(`${d}: sin texto de pendiente`, x.pendiente, false);
        comprueba(`${d}: tiene contenido`, x.caracteres >= 40, `caracteres=${x.caracteres}`);
        igual(`${d}: botones con el contenido centrado`, todo(x.descentrados), todo([]));
        igual(
          `${d}: toda fecha lleva calendario`,
          x.fechas.filter((f) => !f.calendario).length + x.fechasSinCalendario.length,
          0,
        );
        if (x.fechasSinCalendario.length)
          comprueba(`${d}: fechas sin calendario`, false, todo(x.fechasSinCalendario));
        for (const t of x.tablas) {
          const tt = `${d} (tabla «${t.etiqueta}»)`;
          // Fijo cuando hay filas que desplazar; si todas caben, no hace falta.
          comprueba(
            `${tt}: encabezado de columnas fijo`,
            t.encabezadoFijo === true || t.encabezadoFijo === 'sin-desplazamiento',
            `encabezado=${t.encabezadoFijo} posición=${t.posicionEncabezado}`,
          );
          if (t.pie.length)
            igual(
              `${tt}: paginación con Primero, Anterior, Siguiente y Último`,
              t.pie.join(','),
              'primero,anterior,siguiente,ultimo',
            );
          if (t.altoBotonesPie)
            comprueba(
              `${tt}: botones de paginación compactos`,
              t.altoBotonesPie <= 32,
              `alto=${t.altoBotonesPie}`,
            );
          if (t.altoBotonesFila)
            comprueba(
              `${tt}: botones de fila compactos`,
              t.altoBotonesFila <= 32,
              `alto=${t.altoBotonesFila}`,
            );
          // D11 (IT-871): ningún encabezado ni importe se corta, en escritorio ni en celular.
          if (t.encabezadosCortados)
            comprueba(
              `${tt}: ningún encabezado se corta`,
              t.encabezadosCortados.length === 0,
              t.encabezadosCortados.join(' | '),
            );
          if (t.celdasCortadas) {
            const cortadas = [...t.celdasCortadas, ...(t.celdasConPlantillaCortadas ?? [])];
            comprueba(
              `${tt}: ningún importe se corta`,
              cortadas.length === 0,
              cortadas.join(' | '),
            );
          }
        }
        if ((esp.indicadores ?? []).includes(ruta)) {
          comprueba(`${d}: muestra indicadores`, x.indicadores.length > 0, todo(x.indicadores));
          igual(
            `${d}: ningún indicador se corta`,
            x.indicadores
              .filter((k) => k.cortado)
              .map((k) => k.id)
              .join(','),
            '',
          );
        }
        // Inventario mínimo: lo que había antes sigue ahí.
        for (const k of CONTROLES[seccion]?.[ruta] ?? [])
          if (vista === 'escritorio')
            comprueba(`${d}: conserva «${k}»`, x.controles.includes(k), todo(x.controles));

        if (vista !== 'escritorio') continue;
        for (const sel of x.selectores ?? []) {
          const st = `${d} (combo «${sel.etiqueta}»)`;
          const clave = `${ruta}|${sel.etiqueta}`;
          const noEsFiltro =
            (seccion === 'Reportes' && NO_SON_FILTRO_EN_REPORTES.test(sel.etiqueta)) ||
            clave === 'antiguedad|Tipo';
          if (!noEsFiltro && pideTodos(clave))
            igual(`${st}: puede volver a «Todos» (filtro)`, sel.todos, true);
          // Si la pantalla abre ya filtrada (p. ej. la bandeja de autorizaciones en «Pendiente»), «Todos» trae al menos eso.
          if (sel.conTodos && sel.conTodos.filas !== undefined && sel.inicial >= 0) {
            if (!sel.elegidoAntes || TODOS_SEG.test(sel.elegidoAntes))
              igual(
                `${st}: «Todos» quita el filtro y vuelve la lista completa`,
                sel.conTodos.filas,
                sel.inicial,
              );
            else
              comprueba(
                `${st}: «Todos» quita el filtro y trae también lo filtrado`,
                sel.conTodos.filas >= sel.inicial,
                `con Todos=${sel.conTodos.filas} al abrir=${sel.inicial}`,
              );
          }
          if (/^Estado/.test(sel.etiqueta) && !NO_ES_ESTADO.test(sel.etiqueta))
            igual(`${st}: puede volver a «Todos»`, sel.todos, true);
          if (sel.total >= 2 && sel.conOtra !== undefined) {
            if (/^Estado/.test(sel.etiqueta))
              igual(`${st}: elegir otra opción vuelve a consultar`, sel.consultoAlElegir, true);
            if (sel.final !== null && sel.final !== undefined)
              igual(
                `${st}: al volver a «${sel.regresoA}» la lista queda como estaba`,
                sel.final,
                sel.inicial,
              );
          }
        }
        for (const g of x.segmentados ?? []) {
          const st = `${d} (opciones «${g.etiqueta}»)`;
          const clave = `${ruta}|${g.etiqueta}`;
          const todas = (x.controles ?? [])
            .find((c) => c.startsWith(`segmentado:${g.etiqueta} [`))
            ?.replace(/^.*\[|\]$/g, '')
            .split('|');
          if (todas && !NO_SON_FILTRO.has(clave) && !TODOS_PIDE_SERVIDOR.has(clave))
            comprueba(
              `${st}: tiene una opción para ver todo (filtro)`,
              todas.some((t) => TODOS_SEG.test(t)),
              todas.join(' | '),
            );
          for (const o of g.opciones)
            igual(`${st}: «${o.opcion}» se puede elegir`, o.marcada, true);
          igual(`${st}: al volver a la primera la lista queda como estaba`, g.final, g.inicial);
        }
        for (const f of x.fechasProbadas ?? []) {
          const st = `${d} (fecha «${f.etiqueta}»)`;
          comprueba(
            `${st}: rechaza una fecha imposible junto al campo`,
            Boolean(f.errorConImposible),
            todo(f),
          );
          igual(`${st}: el calendario escribe la fecha en el campo`, f.calendarioEscribe, true);
        }
        if (x.busqueda && x.busqueda.inicial > 0) {
          igual(
            `${d} (búsqueda): algo que no existe deja la lista vacía`,
            x.busqueda.sinResultado,
            0,
          );
          comprueba(`${d} (búsqueda): y lo dice`, Boolean(x.busqueda.aviso), todo(x.busqueda));
          igual(
            `${d} (búsqueda): al borrarla vuelve la lista`,
            x.busqueda.final,
            x.busqueda.inicial,
          );
        }
        // Una pantalla que espera un criterio (almacén, cliente, parte) no consulta al cambiar el interruptor: sin filas y
        // sin consulta no hay nada que medir. Si ya mostraba filas, tiene que volver a pedir 50.
        if (x.ver50 && (x.ver50.consultas > 0 || x.ver50.filas > 0))
          comprueba(
            `${d}: «Ver 50 filas» pide 50 por página`,
            x.ver50.pide50,
            (x.ver50.urls ?? []).join(' | '),
          );
      }
    }
  }
  if (esperados.length)
    comprueba(
      'rediseño: Fiscal sin capturar (404 y 422 esperados, no cuentan)',
      true,
      todo(esperados),
    );
  limpieza(v, 'rediseño');
}
