// Guion del capítulo de INVENTARIOS del recorrido «manual» (IT-1297; DEC-345): capturas de los capítulos `existencias/` y
// `conteos-y-ajustes/` del manual de usuario. Corre DENTRO del contenedor de Playwright bajo `navegador/manual.mjs`; lo que
// necesita (personas, almacenes, productos, folios y el archivo de existencia inicial) lo deja `manual-inventarios.mjs`
// (`preparar`). Entran el supervisor (consulta, costos, autoriza) y el almacenista (cuenta, solicita, envía y recibe); se llega
// a cada pantalla con clics, como un usuario (`page.goto` solo en la entrada, dentro de `entrar`), y cada captura se toma con
// `capturaManual` con el nombre fijo de la ficha. Lo que se abre solo para fotografiar (formularios, cuadros de envío,
// recepción y cierre) se cancela: el guion no cambia nada.
//
// Las capturas marcadas † en la ficha (conteo a ciegas y diferencias de un conteo) solo se toman con el visto bueno escrito del
// coordinador: su código está aquí, pero quedan apagadas mientras su nombre no esté en `DAGA_CON_VISTO_BUENO`. Las que esperan
// otra ficha (`ESPERAN_FICHA`, hoy la 13 de Ubicaciones hasta IT-1315) también quedan apagadas, con su motivo.
// No importa `playwright-core` ni `lib.mjs` al cargarse, para probarlo en Node (`manual-inventarios.prueba.mjs`).
import { capturaManual, rutaCoincide } from './captura-manual.mjs';

const EXI = 'existencias';
const CYA = 'conteos-y-ajustes';

/**
 * Las capturas del capítulo, en el orden de la ficha IT-1297 (carpeta, nombre, ruta y texto alternativo propuesto para quien
 * las cite). `daga`: solo con el visto bueno escrito del coordinador. `requiere`: un estado que la siembra todavía no puede
 * dejar por la API (la captura queda apagada; ver `PENDIENTES_DE_SIEMBRA`).
 */
export const CAPTURAS = Object.freeze(
  [
    [
      EXI,
      '01-existencias-lista',
      '/existencias/saldos',
      'Lista de existencias por producto y almacén',
    ],
    [
      EXI,
      '02-existencias-kardex',
      '/existencias/saldos',
      'Movimientos de un producto en un almacén',
    ],
    [
      EXI,
      '03-reservas-lista',
      '/existencias/reservas',
      'Lista de reservas',
      { requiere: 'reserva' },
    ],
    [EXI, '04-negativos-lista', '/existencias/negativos', 'Lista de negativos pendientes'],
    [
      EXI,
      '05-existencia-inicial-simulada',
      '/existencias/apertura',
      'Simulación de la existencia inicial',
    ],
    [
      EXI,
      '06-existencia-inicial-errores',
      '/existencias/apertura',
      'Simulación con filas por corregir',
    ],
    [EXI, '07-minimos-lista', '/existencias/minimos', 'Lista de mínimos y máximos'],
    [
      EXI,
      '08-minimos-definir',
      '/existencias/minimos',
      'Formulario para definir mínimo, reorden y máximo',
    ],
    [EXI, '09-resurtido-lista', '/existencias/resurtido', 'Lista de resurtido'],
    [EXI, '10-sin-movimiento-lista', '/existencias/sin-movimiento', 'Productos sin movimiento'],
    [EXI, '11-valuacion', '/existencias/valuacion', 'Valuación del inventario'],
    [EXI, '12-almacenes-lista', '/existencias/almacenes', 'Lista de almacenes'],
    [EXI, '13-almacen-ubicaciones', '/existencias/almacenes', 'Ubicaciones de un almacén'],
    [EXI, '14-verificacion-saldos', '/existencias/verificacion', 'Verificación de saldos'],
    [CYA, '01-conteos-lista', '/existencias/conteos', 'Lista de conteos'],
    [CYA, '02-conteo-abrir', '/existencias/conteos', 'Cuadro para abrir un conteo'],
    [
      CYA,
      '03-conteo-captura-ciega',
      '/existencias/conteos/:id',
      'Captura de un conteo a ciegas',
      { daga: true },
    ],
    [
      CYA,
      '04-conteo-diferencias',
      '/existencias/conteos/:id',
      'Diferencias de un conteo por autorizar',
      { daga: true },
    ],
    [CYA, '05-ajustes-lista', '/existencias/ajustes', 'Lista de ajustes y mermas'],
    [CYA, '06-ajuste-solicitar', '/existencias/ajustes', 'Formulario para solicitar un ajuste'],
    [CYA, '07-ajuste-autorizar', '/existencias/ajustes', 'Ajuste listo para autorizar'],
    [CYA, '08-traspasos-lista', '/existencias/traspasos', 'Lista de traspasos'],
    [
      CYA,
      '09-traspaso-solicitar',
      '/existencias/traspasos',
      'Formulario para solicitar un traspaso',
    ],
    [CYA, '10-traspaso-enviar', '/existencias/traspasos', 'Cuadro para confirmar el envío'],
    [CYA, '11-traspaso-recibir', '/existencias/traspasos', 'Cuadro para recibir un traspaso'],
    [
      CYA,
      '12-traspaso-diferencia',
      '/existencias/traspasos',
      'Cierre de un traspaso con diferencia',
    ],
  ].map(([carpeta, nombre, ruta, alt, extra = {}]) =>
    Object.freeze({ carpeta, nombre, ruta, alt, daga: false, requiere: null, ...extra }),
  ),
);

/**
 * Las capturas † que el coordinador aprobó por escrito en la ficha IT-1297 (nombres de `CAPTURAS`). Vacía: ninguna † se toma
 * ni se siembra lo que necesita. Para encenderla se agrega aquí su nombre, en un commit que cite el visto bueno.
 */
export const DAGA_CON_VISTO_BUENO = Object.freeze([]);

/**
 * Estados que la siembra todavía no puede dejar por la API (vacía: todos se siembran). La reserva abierta de `03-reservas-lista`
 * ya se siembra con una orden de Taller con presupuesto autorizado (decisión del coordinador, 405de5d5e): Taller viene
 * encendido en todo paquete y su autorización reserva la refacción en INV (`IReservas.ReservarAsync`).
 */
export const PENDIENTES_DE_SIEMBRA = Object.freeze([]);

/**
 * Capturas que esperan otra ficha antes de tomarse (nombre → por qué). Apagadas hasta que esa ficha esté en `main`; al
 * fusionarse se quita su renglón en un commit que lo cite.
 */
export const ESPERAN_FICHA = Object.freeze({
  '13-almacen-ubicaciones': 'espera IT-1315, desborde del panel de Ubicaciones',
});

/** Las capturas que se toman en esta corrida, en orden. */
export function capturasHabilitadas({
  daga = DAGA_CON_VISTO_BUENO,
  pendientes = PENDIENTES_DE_SIEMBRA,
  esperan = ESPERAN_FICHA,
} = {}) {
  return CAPTURAS.filter(
    (x) =>
      (!x.daga || daga.includes(x.nombre)) &&
      !(x.requiere && pendientes.includes(x.requiere)) &&
      !Object.hasOwn(esperan, x.nombre),
  );
}

/** Hoy en la sucursal (el contenedor corre en America/Mexico_City), como AAAA-MM-DD. */
export const hoy = (ahora = new Date()) =>
  new Intl.DateTimeFormat('en-CA', { timeZone: 'America/Mexico_City' }).format(ahora);

// ——— Ayudas de pantalla (las mismas formas que el recorrido de inventarios, sin sus textos) ———

/** Elige una opción de un `ui-selector` por su etiqueta, dentro de `zona`. */
async function elegirEn(zona, p, etiqueta, opcion) {
  await zona.getByRole('combobox', { name: etiqueta, exact: true }).click();
  await p
    .getByRole('option', { name: opcion, exact: typeof opcion === 'string' })
    .first()
    .click();
}

/** Busca el producto por código en `app-selector-concepto` y lo elige. */
async function elegirProducto(zona, p, codigo, etiqueta = 'Producto') {
  const caja = zona.getByPlaceholder('Código, código de barras o nombre');
  await caja.fill(codigo);
  await Promise.all([
    p.waitForResponse((r) => r.url().includes('/cat/conceptos') && r.request().method() === 'GET'),
    caja.press('Enter'),
  ]);
  await elegirEn(zona, p, etiqueta, new RegExp(codigo));
}

/** Las filas de datos de una `ui-tabla`. */
const filas = (zona) => zona.locator('[role=row].fila:not(.encabezado)');

/** Cancela un panel o cuadro; si pregunta por lo capturado («Salir y descartar»), descarta. */
/**
 * Sale del modo enviar o recibir del detalle de un traspaso sin guardar: «Cancelar» puede preguntar si descarta lo
 * capturado (las cantidades vienen precargadas); se acepta y se espera a que el detalle vuelva a mostrar «Cerrar».
 */
async function salirDelModo(p, d) {
  await d.getByRole('button', { name: 'Cancelar', exact: true }).last().click();
  const pregunta = p.locator('app-confirmacion');
  try {
    await pregunta.waitFor({ timeout: 1500 });
    await pregunta.getByRole('button').last().click();
    await pregunta.waitFor({ state: 'detached' });
  } catch {
    /* no preguntó */
  }
  await d.getByRole('button', { name: 'Cerrar', exact: true }).last().waitFor();
}

async function cancelar(p, zona, boton = 'Cancelar') {
  await zona.getByRole('button', { name: boton, exact: true }).last().click();
  const pregunta = p.locator('app-confirmacion');
  try {
    await pregunta.waitFor({ timeout: 1500 });
    await pregunta.getByRole('button').last().click();
    await pregunta.waitFor({ state: 'detached' });
  } catch {
    /* no preguntó: no había nada capturado */
  }
  await zona.waitFor({ state: 'detached' });
}

/**
 * Lo que se recorre. `tomar(p, nombre)` captura si la captura está habilitada y devuelve si lo hizo; cada paso de pantalla
 * se salta entero si ninguna de sus capturas está habilitada. `lib` se pasa desde fuera (en las pruebas, de mentira), y
 * `capturas` también, para probar las † sin encenderlas.
 */
export async function recorrerInventarios({
  navegador,
  siembra: s,
  datos,
  lib,
  capturas = capturasHabilitadas(),
}) {
  const { entrar, irA, paso } = lib;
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
  /** Existencias > subsección, con clics, y espera a estar en su ruta. */
  const ir = async (p, subseccion, ruta) => {
    await irA(p, 'Existencias', subseccion);
    await p.waitForURL((u) => rutaCoincide(ruta, u.href));
  };
  const { principal, bodega } = s.almacenes;
  const P = s.productos;

  const supervisor = (await entrar(navegador, 'supervisor', s.supervisor)).p;
  const almacenista = (await entrar(navegador, 'almacenista', s.almacenista)).p;

  // ——— Existencias (supervisor: tiene costos y autoriza) ———
  const sp = supervisor;
  await paso('manual inventarios: lista de existencias y kardex', async () => {
    if (!hay('01-existencias-lista', '02-existencias-kardex')) return;
    await irA(sp, 'Existencias');
    await sp.waitForURL((u) => rutaCoincide('/existencias/saldos', u.href));
    const lista = sp.locator('app-existencias');
    await filas(lista).first().waitFor();
    await tomar(sp, '01-existencias-lista');
    await elegirEn(lista, sp, 'Almacén', principal.etiqueta);
    const buscar = lista.getByLabel('Buscar producto');
    await buscar.fill(P.kardex.codigo);
    await buscar.press('Enter');
    await lista
      .getByRole('button', { name: `Kardex de ${P.kardex.nombre}` })
      .first()
      .click();
    const k = sp.locator('app-kardex');
    await k.locator('[data-kardex]').waitFor();
    await tomar(sp, '02-existencias-kardex');
    await k.getByRole('button', { name: 'Cerrar', exact: true }).click();
    await k.waitFor({ state: 'detached' });
  });

  await paso('manual inventarios: reservas', async () => {
    if (!hay('03-reservas-lista')) return;
    await ir(sp, 'Reservas', '/existencias/reservas');
    await filas(sp.locator('app-reservas')).first().waitFor();
    await tomar(sp, '03-reservas-lista');
  });

  await paso('manual inventarios: negativos pendientes', async () => {
    if (!hay('04-negativos-lista')) return;
    await ir(sp, 'Negativos pendientes', '/existencias/negativos');
    await filas(sp.locator('app-negativos'))
      .filter({ hasText: P.negativo.nombre })
      .first()
      .waitFor();
    await tomar(sp, '04-negativos-lista');
  });

  await paso('manual inventarios: mínimos y máximos', async () => {
    if (!hay('07-minimos-lista', '08-minimos-definir')) return;
    await ir(sp, 'Mínimos y máximos', '/existencias/minimos');
    const lista = sp.locator('app-minimos');
    await filas(lista).first().waitFor();
    await tomar(sp, '07-minimos-lista');
    if (!hay('08-minimos-definir')) return;
    await lista.locator('[data-nuevo]').click();
    const f = sp.locator('app-minimo-formulario');
    await f.waitFor();
    await elegirProducto(f, sp, P.umbral.codigo);
    await elegirEn(f, sp, 'Almacén', principal.etiqueta);
    await f.locator('[data-buscando]').waitFor({ state: 'detached' });
    await f.getByLabel('Mínimo', { exact: true }).fill(String(s.umbral.minimo));
    await f.getByLabel('Punto de reorden', { exact: true }).fill(String(s.umbral.puntoReorden));
    await f.getByLabel('Máximo', { exact: true }).fill(String(s.umbral.maximo));
    await tomar(sp, '08-minimos-definir');
    await cancelar(sp, f);
  });

  await paso('manual inventarios: resurtido', async () => {
    if (!hay('09-resurtido-lista')) return;
    await ir(sp, 'Resurtido', '/existencias/resurtido');
    await filas(sp.locator('app-resurtido')).first().waitFor();
    await tomar(sp, '09-resurtido-lista');
  });

  await paso('manual inventarios: sin movimiento', async () => {
    if (!hay('10-sin-movimiento-lista')) return;
    await ir(sp, 'Sin movimiento', '/existencias/sin-movimiento');
    const lista = sp.locator('app-sin-movimiento');
    await lista
      .getByLabel('Días sin movimiento', { exact: true })
      .fill(String(s.diasSinMovimiento));
    await lista.locator('[data-consultar]').click();
    await filas(lista).first().waitFor();
    await tomar(sp, '10-sin-movimiento-lista');
  });

  await paso('manual inventarios: valuación', async () => {
    if (!hay('11-valuacion')) return;
    await ir(sp, 'Valuación', '/existencias/valuacion');
    const lista = sp.locator('app-valuacion');
    await lista.locator('app-campo-fecha input:not([data-calendario])').first().fill(hoy());
    await lista.locator('[data-consultar]').click();
    await lista.locator('[data-valor-total]').waitFor();
    await filas(lista).first().waitFor();
    await tomar(sp, '11-valuacion');
  });

  await paso('manual inventarios: almacenes y ubicaciones', async () => {
    if (!hay('12-almacenes-lista', '13-almacen-ubicaciones')) return;
    await ir(sp, 'Almacenes', '/existencias/almacenes');
    const lista = sp.locator('app-almacenes');
    await filas(lista).nth(1).waitFor();
    await tomar(sp, '12-almacenes-lista');
    if (!hay('13-almacen-ubicaciones')) return;
    await lista.getByRole('button', { name: `Ubicaciones de ${principal.nombre}` }).click();
    const u = sp.locator('app-ubicaciones');
    await u.locator('[data-ubicaciones]').waitFor();
    await tomar(sp, '13-almacen-ubicaciones');
    await cancelar(sp, u, 'Cerrar');
  });

  await paso('manual inventarios: verificación de saldos', async () => {
    if (!hay('14-verificacion-saldos')) return;
    await ir(sp, 'Verificación de saldos', '/existencias/verificacion');
    await sp.getByRole('heading', { name: 'Verificación de saldos', level: 2 }).waitFor();
    await tomar(sp, '14-verificacion-saldos');
  });

  await paso('manual inventarios: ajustes, vista de quien autoriza', async () => {
    if (!hay('05-ajustes-lista', '07-ajuste-autorizar')) return;
    await ir(sp, 'Ajustes y mermas', '/existencias/ajustes');
    const lista = sp.locator('app-ajustes');
    await filas(lista).first().waitFor();
    await tomar(sp, '05-ajustes-lista');
    if (!hay('07-ajuste-autorizar')) return;
    await lista.getByRole('button', { name: `Ver ajuste ${s.folios.ajusteSolicitado}` }).click();
    const d = sp.locator('app-ajuste-detalle');
    await d.locator('[data-autorizar]').waitFor();
    await tomar(sp, '07-ajuste-autorizar');
    await cancelar(sp, d, 'Cerrar');
  });

  await paso('manual inventarios: lista de traspasos', async () => {
    if (!hay('08-traspasos-lista')) return;
    await ir(sp, 'Traspasos', '/existencias/traspasos');
    await filas(sp.locator('app-traspasos')).first().waitFor();
    await tomar(sp, '08-traspasos-lista');
  });

  // †: el conteo cerrado de la bodega, visto por quien autoriza.
  await paso('manual inventarios: diferencias de un conteo (†)', async () => {
    if (!hay('04-conteo-diferencias')) return;
    await ir(sp, 'Conteos', '/existencias/conteos');
    await sp.getByRole('button', { name: `Abrir conteo ${s.folios.conteoCerrado}` }).click();
    await sp.waitForURL((u) => rutaCoincide('/existencias/conteos/:id', u.href));
    await sp.locator('app-conteo-detalle [data-diferencia]').first().waitFor();
    await tomar(sp, '04-conteo-diferencias');
  });

  // La existencia inicial va al final del supervisor: con un archivo elegido, salir de la pantalla pregunta.
  await paso('manual inventarios: existencia inicial simulada', async () => {
    if (!hay('05-existencia-inicial-simulada', '06-existencia-inicial-errores')) return;
    await ir(sp, 'Existencia inicial', '/existencias/apertura');
    const pagina = sp.locator('app-apertura');
    await elegirEn(pagina, sp, 'Almacén de la existencia inicial', bodega.etiqueta);
    const simular = async (contenido) => {
      await pagina.locator('[data-archivo]').setInputFiles({
        name: s.csv.nombre,
        mimeType: 'text/csv',
        buffer: Buffer.from(contenido, 'utf8'),
      });
      await Promise.all([
        sp.waitForResponse(
          (r) => r.url().includes('/inv/aperturas') && r.request().method() === 'POST',
        ),
        pagina.locator('[data-simular]').click(),
      ]);
      await pagina.locator('[data-resultado]').waitFor();
    };
    if (hay('05-existencia-inicial-simulada')) {
      await simular(s.csv.bueno);
      await tomar(sp, '05-existencia-inicial-simulada');
    }
    if (hay('06-existencia-inicial-errores')) {
      await simular(s.csv.conError);
      await pagina.locator('[data-fila-error]').first().waitFor();
      await tomar(sp, '06-existencia-inicial-errores');
    }
  });

  // ——— Conteos, ajustes y traspasos (almacenista: cuenta, solicita, envía y recibe) ———
  const a = almacenista;
  await paso('manual inventarios: conteos', async () => {
    if (!hay('01-conteos-lista', '02-conteo-abrir', '03-conteo-captura-ciega')) return;
    await ir(a, 'Conteos', '/existencias/conteos');
    const lista = a.locator('app-conteos');
    await filas(lista).first().waitFor();
    await tomar(a, '01-conteos-lista');
    if (hay('02-conteo-abrir')) {
      await lista.locator('[data-nuevo]').click();
      const f = a.locator('app-conteo-nuevo');
      await f.waitFor();
      await elegirEn(f, a, 'Almacén', bodega.etiqueta);
      await elegirEn(f, a, 'Tipo de conteo', 'Completo (todo lo que tiene saldo)');
      await tomar(a, '02-conteo-abrir');
      await cancelar(a, f);
    }
    // †: la ficha del conteo abierto, sin la existencia esperada.
    if (hay('03-conteo-captura-ciega')) {
      await a.getByRole('button', { name: `Abrir conteo ${s.folios.conteoAbierto}` }).click();
      await a.waitForURL((u) => rutaCoincide('/existencias/conteos/:id', u.href));
      await a.locator('app-conteo-detalle [data-ciego]').waitFor();
      await tomar(a, '03-conteo-captura-ciega');
    }
  });

  await paso('manual inventarios: solicitar un ajuste', async () => {
    if (!hay('06-ajuste-solicitar')) return;
    await ir(a, 'Ajustes y mermas', '/existencias/ajustes');
    await a.locator('app-ajustes [data-nuevo]').click();
    const f = a.locator('app-ajuste-formulario');
    await f.waitFor();
    await elegirEn(f, a, 'Almacén', principal.etiqueta);
    await elegirEn(f, a, 'Motivo', s.motivoDelAjuste);
    await elegirProducto(f, a, P.ajuste.codigo);
    await elegirEn(f, a, 'Sentido', 'Entrada');
    await f.getByLabel('Cantidad', { exact: true }).fill('2');
    await f.locator('[data-agregar-linea]').click();
    await f.locator('[data-linea]').waitFor();
    await tomar(a, '06-ajuste-solicitar');
    await cancelar(a, f);
  });

  await paso('manual inventarios: traspasos del almacenista', async () => {
    if (
      !hay(
        '09-traspaso-solicitar',
        '10-traspaso-enviar',
        '11-traspaso-recibir',
        '12-traspaso-diferencia',
      )
    )
      return;
    await ir(a, 'Traspasos', '/existencias/traspasos');
    const lista = a.locator('app-traspasos');
    await filas(lista).first().waitFor();
    if (hay('09-traspaso-solicitar')) {
      await lista.locator('[data-nuevo]').click();
      const f = a.locator('app-traspaso-formulario');
      await f.waitFor();
      await elegirEn(f, a, 'Almacén de origen', principal.etiqueta);
      await elegirEn(f, a, 'Almacén de destino', bodega.etiqueta);
      await elegirProducto(f, a, P.traspasoNuevo.codigo);
      await f.getByLabel('Cantidad', { exact: true }).fill('3');
      await f.locator('[data-agregar-linea]').click();
      await f.locator('[data-linea]').waitFor();
      await tomar(a, '09-traspaso-solicitar');
      await cancelar(a, f);
    }
    const abrir = async (folio) => {
      await a.getByRole('button', { name: `Ver traspaso ${folio}` }).click();
      const d = a.locator('app-traspaso-detalle');
      await d.locator('[data-datos]').waitFor();
      return d;
    };
    if (hay('10-traspaso-enviar')) {
      const d = await abrir(s.folios.traspasoAutorizado);
      await d.locator('[data-enviar]').click();
      await d.locator('[data-enviar-linea]').first().waitFor();
      await tomar(a, '10-traspaso-enviar');
      await salirDelModo(a, d);
      await cancelar(a, d, 'Cerrar');
    }
    if (hay('11-traspaso-recibir')) {
      const d = await abrir(s.folios.traspasoEnviado);
      await d.locator('[data-recibir]').click();
      await d.locator('[data-recibida-linea]').first().waitFor();
      await tomar(a, '11-traspaso-recibir');
      await salirDelModo(a, d);
      await cancelar(a, d, 'Cerrar');
    }
    if (hay('12-traspaso-diferencia')) {
      const d = await abrir(s.folios.traspasoConDiferencia);
      await d.locator('[data-cerrar]').click();
      const m = a.locator('app-motivo');
      await m.waitFor();
      await m.getByLabel('Motivo', { exact: true }).fill(s.motivoDelCierre);
      await tomar(a, '12-traspaso-diferencia');
      await cancelar(a, m);
      await cancelar(a, d, 'Cerrar');
    }
  });
}

export async function recorrer({ navegador, siembra, datos }) {
  const lib = await import('./lib.mjs');
  await recorrerInventarios({ navegador, siembra, datos, lib });
}
