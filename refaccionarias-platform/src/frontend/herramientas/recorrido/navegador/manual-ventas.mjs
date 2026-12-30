// Guion del capítulo de VENTAS del recorrido «manual» (IT-1298; DEC-345): capturas de los capítulos `mostrador/`,
// `cotizaciones/`, `anticipos/` y `devoluciones/` del manual de usuario. Corre DENTRO del contenedor de Playwright bajo
// `navegador/manual.mjs`; lo que necesita (personas, productos, clientes y folios) lo deja `manual-ventas.mjs` (`preparar`).
// Entran tres personas: el vendedor (venta de mostrador, ventas en espera y cotizaciones), el cajero con su turno abierto
// (documentos, devoluciones, cancelación y anticipos) y el supervisor (reglas de descuento). Se llega a cada pantalla con
// clics, como un usuario (`page.goto` solo en la entrada, dentro de `entrar`), y cada captura se toma con `capturaManual` con
// el nombre que ya citan los capítulos. Lo que se abre solo para fotografiar (ticket, descuento, faltantes, alta urgente,
// aviso de conversión, devolución, cancelación, anticipo nuevo) se cancela o se cierra: el guion no registra nada.
//
// La captura † de la ficha (`anticipos/03-anticipo-aplicar`, orden de botones pendiente de DEC-330 punto 6) solo se toma con
// el visto bueno escrito del coordinador: su código está aquí, pero queda apagada mientras su nombre no esté en
// `DAGA_CON_VISTO_BUENO`. No importa `playwright-core` ni `lib.mjs` al cargarse, para probarlo en Node
// (`manual-ventas.prueba.mjs`).
import { capturaManual, rutaCoincide } from './captura-manual.mjs';

const MOS = 'mostrador';
const COT = 'cotizaciones';
const ANT = 'anticipos';
const DEV = 'devoluciones';

/**
 * Las capturas del capítulo, en el orden de la ficha IT-1298 (carpeta, nombre, ruta y el texto alternativo con que la cita su
 * capítulo). `daga`: solo con el visto bueno escrito del coordinador. La ruta es la de la página que queda a la vista: un
 * panel o un cuadro no la cambia (el aviso de conversión se abre ya en `/venta`).
 */
export const CAPTURAS = Object.freeze(
  [
    [MOS, '01-venta-vacia', '/venta', 'Venta de mostrador sin productos'],
    [MOS, '02-venta-busqueda', '/venta', 'Resultados de una búsqueda en la venta'],
    [MOS, '03-venta-con-lineas', '/venta', 'Venta con varias líneas en el ticket'],
    [MOS, '04-venta-descuento', '/venta', 'Línea con descuento en el ticket'],
    [MOS, '05-venta-sin-existencia', '/venta', 'Cuadro de productos sin existencia suficiente'],
    [MOS, '06-alta-urgente', '/venta', 'Cuadro para dar de alta la pieza'],
    [MOS, '07-ventas-en-espera', '/ventas/en-espera', 'Lista de ventas en espera'],
    [MOS, '08-documentos-lista', '/ventas/documentos', 'Lista de documentos de venta'],
    [MOS, '09-documento-detalle', '/ventas/documentos', 'Detalle de un documento de venta'],
    [MOS, '10-reglas-de-descuento', '/ventas/reglas', 'Lista de reglas de descuento'],
    [COT, '01-cotizaciones-lista', '/ventas/cotizaciones', 'Lista de cotizaciones'],
    [COT, '02-cotizacion-nueva', '/venta', 'Ticket listo para guardar como cotización'],
    [COT, '03-cotizacion-convertir', '/venta', 'Aviso antes de convertir la cotización'],
    [COT, '04-cotizacion-vencida', '/venta', 'Aviso de cotización vencida'],
    [ANT, '01-anticipos-lista', '/ventas/anticipos', 'Lista de anticipos'],
    [ANT, '02-anticipo-nuevo', '/ventas/anticipos', 'Formulario para recibir un anticipo'],
    [
      ANT,
      '03-anticipo-aplicar',
      '/caja/pendientes',
      'Cuadro para aplicar el anticipo a la venta',
      { daga: true },
    ],
    [ANT, '04-anticipo-detalle', '/ventas/anticipos', 'Detalle de un anticipo con su saldo'],
    [DEV, '01-devoluciones-lista', '/ventas/devoluciones', 'Lista de devoluciones registradas'],
    [
      DEV,
      '02-devolucion-parcial',
      '/ventas/documentos',
      'Lista de líneas con las cantidades por devolver',
    ],
    [
      DEV,
      '03-devolucion-reembolso',
      '/ventas/documentos',
      'Recuadro con el importe y el reembolso en caja',
    ],
    [
      DEV,
      '04-cancelar-documento',
      '/ventas/documentos',
      'Panel de la venta con el formulario de cancelación',
    ],
  ].map(([carpeta, nombre, ruta, alt, extra = {}]) =>
    Object.freeze({ carpeta, nombre, ruta, alt, daga: false, ...extra }),
  ),
);

/**
 * Las capturas † que el coordinador aprobó por escrito en la ficha IT-1298 (nombres de `CAPTURAS`). Vacía: la † no se toma.
 * Para encenderla se agrega aquí su nombre, en un commit que cite el visto bueno (DEC-330 punto 6 cerrado).
 */
export const DAGA_CON_VISTO_BUENO = Object.freeze([]);

/**
 * Capturas que esperan otra ficha antes de tomarse (nombre → por qué). Hoy ninguna: al aparecer un defecto de producto que
 * impida una captura, se apaga aquí con su motivo en lugar de rodearlo.
 */
export const ESPERAN_FICHA = Object.freeze({});

/** Las capturas que se toman en esta corrida, en orden. */
export function capturasHabilitadas({ daga = DAGA_CON_VISTO_BUENO, esperan = ESPERAN_FICHA } = {}) {
  return CAPTURAS.filter(
    (x) => (!x.daga || daga.includes(x.nombre)) && !Object.hasOwn(esperan, x.nombre),
  );
}

/** Las que quedan pendientes (preparadas y apagadas), con su motivo: las † sin visto bueno y las que esperan ficha. */
export function capturasPendientes({ daga = DAGA_CON_VISTO_BUENO, esperan = ESPERAN_FICHA } = {}) {
  return CAPTURAS.filter(
    (x) => (x.daga && !daga.includes(x.nombre)) || Object.hasOwn(esperan, x.nombre),
  ).map((x) => ({
    carpeta: x.carpeta,
    nombre: x.nombre,
    motivo: Object.hasOwn(esperan, x.nombre)
      ? esperan[x.nombre]
      : '† espera el visto bueno del coordinador (DEC-330 punto 6)',
  }));
}

// ——— Ayudas de pantalla ———

/** Las filas de datos de una `ui-tabla` (las listas de `app-lista-inv`). */
const filas = (zona) => zona.locator('[role=row].fila:not(.encabezado)');

/** Elige una opción de un `ui-selector` por su etiqueta, dentro de `zona`. */
async function elegirEn(zona, p, etiqueta, opcion) {
  await zona.getByRole('combobox', { name: etiqueta, exact: true }).click();
  await p.getByRole('option', { name: opcion, exact: true }).first().click();
}

/** Los diálogos y paneles abiertos (`SuperposicionServicio`: `.ui-dialogo` y `.ui-panel-lateral`). */
const CAPAS = '.ui-dialogo, .ui-panel-lateral';

/**
 * Cierra el diálogo o panel de encima con la X de su encabezado (todos la tienen; los modos de devolver y cancelar no tienen
 * «Cancelar» propio). Si pregunta por lo capturado, descarta. Espera a que haya una capa menos.
 */
async function cerrarCapa(p) {
  const capas = p.locator(CAPAS);
  const antes = await capas.count();
  await capas
    .last()
    .locator('.ui-superposicion__encabezado')
    .getByRole('button', { name: 'Cerrar', exact: true })
    .click();
  await descartarSiPregunta(p);
  await p.waitForFunction(([sel, n]) => document.querySelectorAll(sel).length < n, [CAPAS, antes]);
}

/** Si se abre la confirmación de descartar lo capturado, la acepta (su botón de enviar es el de confirmar). */
async function descartarSiPregunta(p) {
  const pregunta = p.locator('app-confirmacion');
  try {
    await pregunta.waitFor({ timeout: 1500 });
    await pregunta.locator('button[type=submit]').click();
    await pregunta.waitFor({ state: 'detached' });
  } catch {
    /* no preguntó: no había nada capturado */
  }
}

// ——— Venta de mostrador ———

const mostrador = (p) => p.locator('app-venta-mostrador');

/** Espera a que el ticket termine de calcular y muestre su total. */
async function totalListo(p) {
  const v = mostrador(p);
  await v.locator('[data-total-venta]').waitFor();
  await v.locator('[data-calculando]').waitFor({ state: 'detached' });
}

/** Busca el producto por código y lo agrega con su botón «Agregar»; con `cantidad` la escribe en su línea. */
async function agregarProducto(p, { codigo, nombre }, cantidad = 1) {
  const v = mostrador(p);
  await v.getByLabel('Buscar producto', { exact: true }).fill(codigo);
  await v
    .locator('[data-resultados]')
    .getByRole('button', { name: `Agregar ${nombre}`, exact: true })
    .click();
  await v.locator('[data-linea]').filter({ hasText: codigo }).waitFor();
  if (cantidad !== 1) {
    const campo = v.getByLabel(`Cantidad de ${codigo}`, { exact: true });
    await campo.fill(String(cantidad));
    await campo.press('Enter');
  }
  await totalListo(p);
}

/** Elige al cliente del ticket (F3 abre el mismo cuadro). */
async function elegirCliente(p, nombre) {
  await mostrador(p).locator('[data-cliente]').click();
  const d = p.locator('app-dialogo-cliente');
  await d.getByLabel('Buscar cliente', { exact: true }).fill(nombre);
  await d.getByRole('button', { name: `Elegir a ${nombre}`, exact: true }).click();
  await d.waitFor({ state: 'detached' });
  await mostrador(p).locator('.nombre-cliente').filter({ hasText: nombre }).waitFor();
}

/** Deja el ticket vacío con «Cancelar» (pregunta antes de borrar). Así salir de `/venta` no pregunta nada. */
async function vaciarTicket(p) {
  const v = mostrador(p);
  if (await v.locator('[data-ticket-vacio]').count()) return;
  await v.locator('[data-cancelar-venta]').click();
  await p
    .locator('app-confirmacion')
    .getByRole('button', { name: 'Cancelar venta', exact: true })
    .click();
  await v.locator('[data-ticket-vacio]').waitFor();
}

/**
 * Lo que se recorre. `tomar(p, nombre)` captura si la captura está habilitada y devuelve si lo hizo; cada paso de pantalla se
 * salta entero si ninguna de sus capturas está habilitada. `lib` se pasa desde fuera (en las pruebas, de mentira), y
 * `capturas` también, para probar la † sin encenderla.
 */
export async function recorrerVentas({
  navegador,
  siembra: s,
  datos,
  lib,
  capturas = capturasHabilitadas(),
}) {
  const { entrar, irA, paso, observado } = lib;
  const habilitadas = new Map(capturas.map((x) => [x.nombre, x]));
  datos.habilitadas = [...habilitadas.keys()];
  datos.capturadas = [];
  const hay = (...nombres) => nombres.some((n) => habilitadas.has(n));
  const tomar = async (p, nombre) => {
    const x = CAPTURAS.find((y) => y.nombre === nombre);
    if (!x) throw new Error(`Captura desconocida en el guion: ${nombre}`);
    if (!habilitadas.has(nombre)) return false;
    await capturaManual(p, { perfil: 'escritorio', ruta: x.ruta, nombre, carpeta: x.carpeta });
    datos.capturadas.push(nombre);
    return true;
  };
  /** Sección > subsección, con clics, y espera a estar en su ruta. */
  const ir = async (p, seccion, subseccion, ruta) => {
    await irA(p, seccion, subseccion);
    await p.waitForURL((u) => rutaCoincide(ruta, u.href));
  };
  const irAVenta = async (p) => {
    await irA(p, 'Venta');
    await p.waitForURL((u) => rutaCoincide('/venta', u.href));
    await mostrador(p).getByLabel('Buscar producto', { exact: true }).waitFor();
  };
  const P = s.productos;
  const C = s.clientes;
  const F = s.folios;

  const vendedor = (await entrar(navegador, 'vendedor', s.personas.vendedor)).p;
  const cajero = (await entrar(navegador, 'cajero', s.personas.cajero)).p;
  const supervisor = (await entrar(navegador, 'supervisor', s.personas.supervisor)).p;

  // ——— Mostrador (vendedor) ———
  const v = vendedor;
  await paso('manual ventas: venta vacía y búsqueda', async () => {
    if (!hay('01-venta-vacia', '02-venta-busqueda')) return;
    await irAVenta(v);
    await mostrador(v).locator('[data-ticket-vacio]').waitFor();
    await tomar(v, '01-venta-vacia');
    if (!hay('02-venta-busqueda')) return;
    await mostrador(v).getByLabel('Buscar producto', { exact: true }).fill(P.busqueda.texto);
    const resultados = mostrador(v).locator('[data-resultados]');
    for (const r of P.busqueda.resultados)
      await resultados.locator('tr').filter({ hasText: r.codigo }).first().waitFor();
    await tomar(v, '02-venta-busqueda');
    await mostrador(v).getByLabel('Buscar producto', { exact: true }).fill('');
  });

  await paso('manual ventas: ticket con líneas y descuento', async () => {
    if (!hay('03-venta-con-lineas', '04-venta-descuento')) return;
    await irAVenta(v);
    for (const l of P.ticket) await agregarProducto(v, l, l.cantidad);
    await elegirCliente(v, C.venta);
    await totalListo(v);
    await tomar(v, '03-venta-con-lineas');
    if (hay('04-venta-descuento')) {
      await mostrador(v)
        .getByRole('button', { name: `Descuento o precio de ${P.descuento.nombre}`, exact: true })
        .click();
      const d = v.locator('app-dialogo-ajuste');
      await d.getByLabel('Descuento (%)', { exact: true }).fill(String(s.porcentajeDeDescuento));
      await d.locator('[data-aplicar-ajuste]').click();
      await d.waitFor({ state: 'detached' });
      await mostrador(v)
        .locator('[data-linea]')
        .filter({ hasText: P.descuento.codigo })
        .filter({ hasText: 'Pide autorización' })
        .waitFor();
      await totalListo(v);
      await tomar(v, '04-venta-descuento');
    }
    await vaciarTicket(v);
  });

  await paso('manual ventas: productos sin existencia suficiente', async () => {
    if (!hay('05-venta-sin-existencia')) return;
    await irAVenta(v);
    await agregarProducto(v, P.sinExistencia, P.sinExistencia.cantidad);
    await elegirCliente(v, C.venta);
    await mostrador(v)
      .locator('[data-linea]')
      .filter({ hasText: P.sinExistencia.codigo })
      .filter({ hasText: 'Faltan' })
      .waitFor();
    // «pendiente» confirma la venta: el servidor la rechaza por la existencia (BR-VEN-003) con un 422 y se abre el cuadro;
    // nada se registra. Ese 422 es el que el guion provoca, así que no cuenta como error de consola.
    if (observado) observado.esperadoConsola = /\b422 \(Unprocessable/;
    try {
      await mostrador(v).locator('[data-pendiente]').click();
      const d0 = v.locator('app-dialogo-faltantes');
      await d0.locator('[data-faltante]').first().waitFor();
    } finally {
      if (observado) observado.esperadoConsola = null;
    }
    const d = v.locator('app-dialogo-faltantes');
    await tomar(v, '05-venta-sin-existencia');
    await d.getByRole('button', { name: 'Cancelar', exact: true }).click();
    await d.waitFor({ state: 'detached' });
    await vaciarTicket(v);
  });

  await paso('manual ventas: alta urgente de una pieza', async () => {
    if (!hay('06-alta-urgente')) return;
    await irAVenta(v);
    const buscar = mostrador(v).getByLabel('Buscar producto', { exact: true });
    await buscar.fill(s.altaUrgente.codigo);
    await mostrador(v).locator('ui-estado-vacio [data-alta-urgente]').click();
    const d = v.locator('app-alta-urgente');
    await d.getByLabel('Nombre', { exact: true }).fill(s.altaUrgente.nombre);
    await d.getByLabel('Nota: qué llegó y de quién', { exact: true }).fill(s.altaUrgente.nota);
    await tomar(v, '06-alta-urgente');
    await d.getByRole('button', { name: 'Cancelar', exact: true }).click();
    await descartarSiPregunta(v);
    await d.waitFor({ state: 'detached' });
    await buscar.fill('');
  });

  await paso('manual ventas: ticket listo para cotizar', async () => {
    if (!hay('02-cotizacion-nueva')) return;
    await irAVenta(v);
    for (const l of P.cotizacionNueva) await agregarProducto(v, l, l.cantidad);
    await elegirCliente(v, C.cotizacionNueva);
    await totalListo(v);
    await mostrador(v).locator('[data-guardar-cotizacion]').scrollIntoViewIfNeeded();
    await tomar(v, '02-cotizacion-nueva');
    await vaciarTicket(v);
  });

  await paso('manual ventas: ventas en espera', async () => {
    if (!hay('07-ventas-en-espera')) return;
    await ir(v, 'Ventas', 'En espera', '/ventas/en-espera');
    await filas(v.locator('app-en-espera')).filter({ hasText: C.enEspera }).first().waitFor();
    await tomar(v, '07-ventas-en-espera');
  });

  await paso('manual ventas: cotizaciones', async () => {
    if (!hay('01-cotizaciones-lista', '03-cotizacion-convertir', '04-cotizacion-vencida')) return;
    const abrir = async (folio) => {
      await ir(v, 'Ventas', 'Cotizaciones', '/ventas/cotizaciones');
      const lista = v.locator('app-cotizaciones');
      await filas(lista).filter({ hasText: folio }).first().waitFor();
      return lista;
    };
    const convertir = async (folio) => {
      await v.getByRole('button', { name: `Ver cotización ${folio}`, exact: true }).click();
      await v.locator('app-cotizacion-detalle [data-folio]').waitFor();
      // «Convertir en venta» lleva a `/venta`, que avisa antes de convertir (vigencia, precios y existencia).
      await v.locator('app-cotizacion-detalle [data-convertir]').click();
      await v.waitForURL((u) => rutaCoincide('/venta', u.href));
      const aviso = v.locator('app-aviso-conversion');
      await aviso.waitFor();
      return aviso;
    };
    await abrir(F.cotizacionVencida);
    await filas(v.locator('app-cotizaciones'))
      .filter({ hasText: F.cotizacionVigente })
      .first()
      .waitFor();
    await tomar(v, '01-cotizaciones-lista');
    if (hay('03-cotizacion-convertir')) {
      const aviso = await convertir(F.cotizacionVigente);
      await aviso.locator('[data-convertir]').waitFor();
      await tomar(v, '03-cotizacion-convertir');
      await aviso.locator('[data-no-convertir]').click();
      await aviso.waitFor({ state: 'detached' });
      if (hay('04-cotizacion-vencida')) await abrir(F.cotizacionVencida);
    }
    if (hay('04-cotizacion-vencida')) {
      const aviso = await convertir(F.cotizacionVencida);
      await aviso.locator('[data-vencida]').waitFor();
      await tomar(v, '04-cotizacion-vencida');
      await aviso.locator('[data-no-convertir]').click();
      await aviso.waitFor({ state: 'detached' });
    }
  });

  // ——— Documentos, devoluciones, cancelación y anticipos (cajero con su turno abierto) ———
  const c = cajero;
  const abrirDocumento = async (folio) => {
    await ir(c, 'Ventas', 'Documentos', '/ventas/documentos');
    const lista = c.locator('app-documentos');
    await lista.getByLabel('Folio', { exact: true }).fill(folio);
    await c.getByRole('button', { name: `Ver documento ${folio}`, exact: true }).click();
    const d = c.locator('app-documento-detalle');
    await d.locator('[data-total-documento]').waitFor();
    return d;
  };

  await paso('manual ventas: lista y detalle de documentos', async () => {
    if (!hay('08-documentos-lista', '09-documento-detalle')) return;
    await ir(c, 'Ventas', 'Documentos', '/ventas/documentos');
    await filas(c.locator('app-documentos')).filter({ hasText: F.ventaParcial }).first().waitFor();
    await tomar(c, '08-documentos-lista');
    if (!hay('09-documento-detalle')) return;
    const d = await abrirDocumento(F.ventaParcial);
    await d.locator('button[data-devolver]').waitFor();
    await tomar(c, '09-documento-detalle');
    await cerrarCapa(c);
  });

  await paso('manual ventas: devolución parcial y reembolso', async () => {
    if (!hay('02-devolucion-parcial', '03-devolucion-reembolso')) return;
    const d = await abrirDocumento(F.ventaParcial);
    await d.locator('button[data-devolver]').click();
    const panel = c.locator('app-devolucion-panel');
    await panel.locator('[data-lineas]').waitFor();
    const l = P.devolucion;
    await panel
      .getByLabel(`Cantidad a devolver de ${l.nombre}`, { exact: true })
      .fill(String(l.cantidad));
    await elegirEn(panel, c, `Destino de ${l.nombre}`, 'Regresa a la venta');
    await panel.locator('[data-importe-devolucion]').waitFor();
    await panel.locator('[data-calculando]').waitFor({ state: 'detached' });
    await panel.locator('[data-lineas]').scrollIntoViewIfNeeded();
    await tomar(c, '02-devolucion-parcial');
    if (hay('03-devolucion-reembolso')) {
      // «Reembolso» es la resolución con que abre el panel: el recuadro dice cuánto sale por cada forma de pago.
      await panel.locator('[data-renglon-reembolso]').first().waitFor();
      await panel.locator('[data-reembolso]').scrollIntoViewIfNeeded();
      await tomar(c, '03-devolucion-reembolso');
    }
    await cerrarCapa(c);
  });

  await paso('manual ventas: cancelar una venta', async () => {
    if (!hay('04-cancelar-documento')) return;
    const d = await abrirDocumento(F.ventaCancelable);
    await d.locator('[data-cancelar]').click();
    const panel = c.locator('app-cancelacion-panel');
    await panel.locator('[data-renglon-reembolso]').first().waitFor();
    await elegirEn(panel, c, 'Motivo de la cancelación', s.motivoDeCancelacion);
    await panel.locator('[data-cancelar-venta]').scrollIntoViewIfNeeded();
    await tomar(c, '04-cancelar-documento');
    await cerrarCapa(c);
  });

  await paso('manual ventas: lista de devoluciones', async () => {
    if (!hay('01-devoluciones-lista')) return;
    await ir(c, 'Ventas', 'Devoluciones', '/ventas/devoluciones');
    await filas(c.locator('app-devoluciones'))
      .filter({ hasText: F.ventaDevuelta })
      .first()
      .waitFor();
    await tomar(c, '01-devoluciones-lista');
  });

  await paso('manual ventas: anticipos', async () => {
    if (!hay('01-anticipos-lista', '02-anticipo-nuevo', '04-anticipo-detalle')) return;
    await ir(c, 'Ventas', 'Anticipos', '/ventas/anticipos');
    const lista = c.locator('app-anticipos');
    await filas(lista).filter({ hasText: F.anticipo }).first().waitFor();
    await tomar(c, '01-anticipos-lista');
    if (hay('02-anticipo-nuevo')) {
      await lista.locator('[data-recibir]').click();
      const r = c.locator('app-anticipo-recibir');
      await r.locator('[data-elegir-cliente]').click();
      const dc = c.locator('app-dialogo-cliente');
      await dc.getByLabel('Buscar cliente', { exact: true }).fill(C.anticipoNuevo);
      await dc.getByRole('button', { name: `Elegir a ${C.anticipoNuevo}`, exact: true }).click();
      await dc.waitFor({ state: 'detached' });
      await r.locator('[data-cliente]').filter({ hasText: C.anticipoNuevo }).waitFor();
      await r.getByLabel('Importe del anticipo', { exact: true }).fill(s.importeDelAnticipoNuevo);
      await tomar(c, '02-anticipo-nuevo');
      await r.getByRole('button', { name: 'Cancelar', exact: true }).click();
      await r.waitFor({ state: 'detached' });
    }
    if (hay('04-anticipo-detalle')) {
      await c.getByRole('button', { name: `Ver ${F.anticipo}`, exact: true }).click();
      const d = c.locator('app-anticipo-detalle');
      await d.locator('[data-saldo]').waitFor();
      await d.locator('[data-movimientos]').waitFor();
      await tomar(c, '04-anticipo-detalle');
      await d.getByRole('button', { name: 'Cerrar', exact: true }).click();
      await descartarSiPregunta(c);
      await d.waitFor({ state: 'detached' });
    }
  });

  // †: el cuadro de anticipos que se abre al cobrar, en Pendientes de cobro, el documento del cliente con anticipo. Se cierra
  // con la X: no aplica nada ni cobra.
  await paso('manual ventas: aplicar un anticipo (†)', async () => {
    if (!hay('03-anticipo-aplicar')) return;
    await ir(c, 'Caja', 'Pendientes de cobro', '/caja/pendientes');
    await c.getByRole('button', { name: `Cobrar ${F.documentoDelAnticipo}`, exact: true }).click();
    const d = c.locator('app-aplicar-anticipo-dialogo');
    await d.waitFor();
    await tomar(c, '03-anticipo-aplicar');
    await cerrarCapa(c);
  });

  // ——— Reglas de descuento (supervisor: administra precios) ———
  await paso('manual ventas: reglas de descuento', async () => {
    if (!hay('10-reglas-de-descuento')) return;
    const sp = supervisor;
    await ir(sp, 'Ventas', 'Reglas de descuento', '/ventas/reglas');
    await filas(sp.locator('app-reglas')).filter({ hasText: s.reglas[0] }).first().waitFor();
    await tomar(sp, '10-reglas-de-descuento');
  });
}

export async function recorrer({ navegador, siembra, datos }) {
  const lib = await import('./lib.mjs');
  await recorrerVentas({ navegador, siembra, datos, lib });
}
