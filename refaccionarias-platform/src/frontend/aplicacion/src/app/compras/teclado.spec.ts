import { TestBed } from '@angular/core/testing';
import type { HttpTestingController } from '@angular/common/http/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  conSesion,
  limpiar,
  escribir,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { CONCEPTO_A, MOTIVO_A, configurarInv, elegirOpcion } from '../../pruebas/inv';
import { ANA, pagina, permisos } from '../../pruebas/ter-cat';
import { Compras } from './compras';
import { Cotizaciones } from './cotizaciones';
import { COM, COMPRA, PARCIAL, PERMISOS_COM_TODOS, RECEPCION } from './datos-de-prueba';
import { DocumentosProveedor } from './documentos-proveedor';
import { Ordenes } from './ordenes';
import { ProductosProveedor } from './productos-proveedor';
import { Requisiciones } from './requisiciones';

/**
 * Teclado completo en los formularios de Compras (IT-790; diseno-interfaz.md §7 y §9, NFR-USA-01). Misma tabla de casos que
 * `inventarios/teclado.spec.ts` (IT-030) y `credito/teclado.spec.ts` (IT-789). Datos inventados; sin cambios de producto.
 * Enter en un campo no envía el formulario (K1, IT-330): el envío es por su botón, con foco; Enter en los campos de la línea
 * en captura sí la agrega, y así se captura la segunda línea de cada documento.
 */
const esperarMs = (ms: number) => new Promise((r) => setTimeout(r, ms));
const FOCALIZABLES =
  'button:not([disabled]), input:not([disabled]):not([type="hidden"]), [role="combobox"], [tabindex]:not([tabindex="-1"])';
/** El panel que está arriba (los de corrección y devolución se abren sobre el detalle de la compra). */
const panel = () => {
  const todos = document.querySelectorAll('.ui-panel-lateral');
  return todos[todos.length - 1] as HTMLElement;
};
/** El combobox de un `ui-selector` por el comienzo de su etiqueta. */
const comboDe = (raiz: ParentNode, etiqueta: string) =>
  Array.from(raiz.querySelectorAll('ui-selector'))
    .find((x) => (x.querySelector('.etiqueta')?.textContent ?? '').trim().startsWith(etiqueta))
    ?.querySelector<HTMLElement>('[role="combobox"]') ?? null;
const esc = (raiz: HTMLElement) =>
  raiz.dispatchEvent(
    new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true, cancelable: true }),
  );
/** Enter en un campo; devuelve el evento para ver si la pantalla lo atendió (`defaultPrevented`). */
const enter = (campo: Element | null) => {
  const ev = new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true });
  (campo as Element).dispatchEvent(ev);
  return ev;
};

interface Montada {
  ctl: HttpTestingController;
  el: HTMLElement;
  esperar: () => Promise<void>;
}
interface Caso {
  nombre: string;
  /** Monta la pantalla y deja visible el botón que abre el formulario; devuelve ese botón. */
  montar(): Promise<{ m: Montada; abre: HTMLButtonElement }>;
  /** Abre el formulario (el clic ya se dio) y responde lo que la pantalla pide al abrirlo. */
  alAbrir(m: Montada): Promise<void>;
  /**
   * Controles en el orden visual esperado: etiqueta de campo, `sel:` (selector), `css:` o `btn:` (botón por su texto, que debe
   * ser un `button` nativo alcanzable con Tab).
   */
  orden: string[];
  /** Captura lo mínimo para que el envío salga, con las líneas de producto de las dos formas del teclado. */
  llenar(m: Montada): Promise<void>;
  peticion: { metodo: string; url: string; cuerpo: Record<string, unknown> };
  /** Texto del botón de envío. */
  envio: string;
  /** Paneles que quedan abiertos al cerrar con Esc (el detalle de la compra bajo corrección o devolución). */
  paneles?: number;
}

const montarPantalla = async (
  componente: new () => unknown,
  p: string[],
  lista: { url: string; filas: object[] },
): Promise<Montada & { f: ReturnType<typeof TestBed.createComponent> }> => {
  const ctl = configurarInv();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(componente);
  f.detectChanges();
  ctl.expectOne(lista.url).flush(pagina(lista.filas));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement, esperar: () => asentar(f) };
};

const PROVEEDOR = { ...ANA, id: 'pv-1', nombre: 'Proveedor de prueba', roles: ['proveedor'] };
const CONCEPTO_B = {
  ...CONCEPTO_A,
  id: 'c-2',
  codigo: 'COD-002',
  nombre: 'Concepto de prueba dos',
};
const PERMISOS_ORDEN = [
  'com.compra.registrar',
  'cat.costo.consultar',
  'cat.producto.consultar',
  'ter.tercero.consultar',
];

/** Elige el proveedor como una persona: escribe, espera la búsqueda y elige la opción. */
async function elegirProveedor(m: Montada, raiz: ParentNode) {
  escribir(raiz.querySelector('app-selector-tercero ui-busqueda input'), 'Prov');
  await esperarMs(400);
  await m.esperar();
  m.ctl
    .expectOne((r) => r.url === `${API}/ter/terceros` && r.params.get('q') === 'Prov')
    .flush(pagina([PROVEEDOR], 20));
  await m.esperar();
  await elegirOpcion(m.esperar, raiz, 'Proveedor', 'Proveedor de prueba');
}

/**
 * Captura una línea de producto. `via: 'boton'` la agrega con el foco en «Agregar producto» y `via: 'enter'` con Enter en el
 * último campo de la línea, que es lo que hace el teclado sin ratón.
 */
async function agregarLinea(
  m: Montada,
  raiz: HTMLElement,
  concepto: typeof CONCEPTO_A,
  q: string,
  campos: Record<string, string>,
  via: 'boton' | 'enter',
) {
  escribir(raiz.querySelector('app-selector-concepto ui-busqueda input'), q);
  await esperarMs(400);
  await m.esperar();
  m.ctl.expectOne(`${API}/cat/conceptos?pagina=1&tamano=20&q=${q}`).flush(pagina([concepto], 20));
  await m.esperar();
  await elegirOpcion(
    m.esperar,
    raiz.querySelector('app-selector-concepto') as HTMLElement,
    'Producto',
    concepto.codigo,
  );
  let ultimo: HTMLInputElement | null = null;
  for (const [etiqueta, valor] of Object.entries(campos)) {
    ultimo = campoPorEtiqueta(raiz, etiqueta);
    escribir(ultimo, valor);
  }
  if (via === 'boton') {
    const b = boton(raiz, 'Agregar producto') as HTMLButtonElement;
    b.focus();
    expect(document.activeElement).toBe(b);
    b.click();
  } else {
    expect(enter(ultimo).defaultPrevented).toBe(true);
  }
  await m.esperar();
  m.ctl.expectOne(`${API}/cat/conceptos/${concepto.id}`).flush(concepto);
  await m.esperar();
}

/** Marca una casilla o un botón de opción como lo haría la barra espaciadora: con foco y activación. */
const activar = (el: HTMLElement) => {
  el.focus();
  expect(document.activeElement).toBe(el);
  el.click();
};

const COMPRAS_LISTA = `${COM}/compras?pagina=1&tamano=50`;
const RECEPCIONES = `${COM}/compras/cp-1/recepciones?pagina=1&tamano=200`;
const MOTIVOS = `${API}/core/catalogos/motivos`;
const DANADA = {
  ...RECEPCION,
  lineas: [{ ...RECEPCION.lineas[0], cantidadRecibida: 6, cantidadDanada: 2 }],
};

/** Compras con el detalle de una compra parcial abierto (de ahí salen la recepción, la corrección y la devolución). */
async function conDetalle() {
  const m = await montarPantalla(Compras, PERMISOS_COM_TODOS, {
    url: COMPRAS_LISTA,
    filas: [COMPRA],
  });
  activar(boton(m.el, 'Ver compra CP-0001') as HTMLButtonElement);
  await m.esperar();
  m.ctl.expectOne(`${COM}/compras/cp-1`).flush(PARCIAL);
  m.ctl.expectOne(RECEPCIONES).flush(pagina([DANADA], 200));
  await m.esperar();
  return m;
}

/** La pantalla pide los motivos del tipo dado al abrir la corrección o la devolución. */
const motivosAlAbrir = (tipo: string) => async (m: Montada) => {
  await m.esperar();
  const q = m.ctl.expectOne((r) => r.url === MOTIVOS);
  expect(q.request.params.get('tipo')).toBe(tipo);
  q.flush(pagina([{ ...MOTIVO_A, tipo }], 200));
  await m.esperar();
};

/** Proveedor, documento y dos líneas de la compra directa: la primera con el botón y la segunda con Enter. */
async function llenarCompra(m: Montada) {
  await elegirProveedor(m, panel());
  escribir(campoPorEtiqueta(panel(), 'Documento del proveedor'), 'F-100');
  await agregarLinea(
    m,
    panel(),
    CONCEPTO_A,
    'COD',
    { Cantidad: '10', 'Costo unitario': '12.37' },
    'boton',
  );
  await agregarLinea(
    m,
    panel(),
    CONCEPTO_B,
    'DOS',
    { Cantidad: '4', 'Costo unitario': '30.41' },
    'enter',
  );
}

const CASOS: Caso[] = [
  {
    nombre: 'requisición',
    async montar() {
      const m = await montarPantalla(
        Requisiciones,
        ['com.requisicion.registrar', 'cat.producto.consultar'],
        { url: `${API}/com/requisiciones?pagina=1&tamano=50`, filas: [] },
      );
      return { m, abre: boton(m.el, 'Registrar requisición') as HTMLButtonElement };
    },
    async alAbrir() {
      /* no pide nada al abrir */
    },
    orden: [
      'Área',
      'Observaciones',
      'css:app-selector-concepto input',
      'Cantidad',
      'Fecha requerida',
      'Nota de la línea',
      'btn:Agregar producto',
    ],
    async llenar(m) {
      escribir(campoPorEtiqueta(panel(), 'Área'), 'Almacén de prueba');
      await agregarLinea(
        m,
        panel(),
        CONCEPTO_A,
        'COD',
        { Cantidad: '7.5', 'Nota de la línea': 'uno' },
        'boton',
      );
      await agregarLinea(
        m,
        panel(),
        CONCEPTO_B,
        'DOS',
        { Cantidad: '2.25', 'Nota de la línea': 'dos' },
        'enter',
      );
    },
    peticion: {
      metodo: 'POST',
      url: `${API}/com/requisiciones`,
      cuerpo: {
        area: 'Almacén de prueba',
        lineas: [
          { conceptoId: 'c-1', cantidad: 7.5, nota: 'uno' },
          { conceptoId: 'c-2', cantidad: 2.25, nota: 'dos' },
        ],
      },
    },
    envio: 'Registrar requisición',
  },
  {
    nombre: 'orden de compra',
    async montar() {
      const m = await montarPantalla(Ordenes, PERMISOS_ORDEN, {
        url: `${API}/com/ordenes?pagina=1&tamano=50`,
        filas: [],
      });
      return { m, abre: boton(m.el, 'Crear orden') as HTMLButtonElement };
    },
    async alAbrir() {
      /* no pide nada al abrir */
    },
    orden: [
      'sel:Origen',
      'css:app-selector-tercero input',
      'Fecha de entrega esperada',
      'Observaciones',
      'css:app-selector-concepto input',
      'Cantidad',
      'Costo unitario sin impuestos',
      'btn:Agregar producto',
    ],
    async llenar(m) {
      await elegirProveedor(m, panel());
      await agregarLinea(
        m,
        panel(),
        CONCEPTO_A,
        'COD',
        { Cantidad: '10', 'Costo unitario': '12.37' },
        'boton',
      );
      await agregarLinea(
        m,
        panel(),
        CONCEPTO_B,
        'DOS',
        { Cantidad: '4', 'Costo unitario': '30.41' },
        'enter',
      );
    },
    peticion: {
      metodo: 'POST',
      url: `${API}/com/ordenes`,
      cuerpo: {
        proveedorId: 'pv-1',
        lineas: [
          { conceptoId: 'c-1', cantidad: 10, costoUnitario: 12.37 },
          { conceptoId: 'c-2', cantidad: 4, costoUnitario: 30.41 },
        ],
      },
    },
    envio: 'Crear orden',
  },
  {
    nombre: 'cotización de proveedor',
    async montar() {
      const m = await montarPantalla(Cotizaciones, PERMISOS_ORDEN, {
        url: `${API}/com/cotizaciones-proveedor?pagina=1&tamano=50`,
        filas: [],
      });
      return { m, abre: boton(m.el, 'Registrar cotización') as HTMLButtonElement };
    },
    async alAbrir(m) {
      await m.esperar();
      m.ctl
        .expectOne(`${API}/com/requisiciones?pagina=1&tamano=50&pendientes=true`)
        .flush(pagina([]));
      m.ctl.expectOne(`${API}/core/sesiones/contexto`).flush({
        empresa: { id: 'e-1', nombre: 'Empresa de ejemplo' },
        sucursal: {
          id: 's-1',
          codigo: 'CEN',
          nombre: 'Centro',
          zonaHoraria: 'America/Mexico_City',
        },
      });
      await m.esperar();
    },
    orden: [
      'css:app-selector-tercero input',
      'sel:Requisición',
      'Referencia del proveedor',
      'Fecha de la cotización',
      'Vigente hasta',
      'Plazo de entrega',
      'css:app-selector-concepto input',
      'Cantidad',
      'Costo unitario sin IVA',
      'btn:Agregar producto',
    ],
    async llenar(m) {
      await elegirProveedor(m, panel());
      escribir(campoPorEtiqueta(panel(), 'Fecha de la cotización'), '2026-12-01');
      await agregarLinea(
        m,
        panel(),
        CONCEPTO_A,
        'COD',
        { Cantidad: '5', 'Costo unitario': '8.63' },
        'boton',
      );
      await agregarLinea(
        m,
        panel(),
        CONCEPTO_B,
        'DOS',
        { Cantidad: '3', 'Costo unitario': '19.07' },
        'enter',
      );
    },
    peticion: {
      metodo: 'POST',
      url: `${API}/com/cotizaciones-proveedor`,
      cuerpo: {
        proveedorId: 'pv-1',
        fecha: '2026-12-01',
        lineas: [
          { conceptoId: 'c-1', cantidad: 5, costoUnitario: 8.63 },
          { conceptoId: 'c-2', cantidad: 3, costoUnitario: 19.07 },
        ],
      },
    },
    envio: 'Registrar cotización',
  },
  {
    nombre: 'documento del proveedor',
    async montar() {
      const m = await montarPantalla(
        DocumentosProveedor,
        ['com.documento_proveedor.registrar', 'ter.tercero.consultar', 'cat.costo.consultar'],
        { url: `${API}/com/documentos-proveedor?pagina=1&tamano=50`, filas: [] },
      );
      return { m, abre: boton(m.el, 'Registrar documento') as HTMLButtonElement };
    },
    async alAbrir() {
      /* los orígenes se piden al elegir al proveedor */
    },
    orden: [
      'sel:Tipo de documento',
      'css:app-selector-tercero input',
      'Folio del proveedor',
      'Fecha del documento',
      'Vence',
      'Subtotal',
      'Impuestos',
      'Observaciones',
    ],
    async llenar(m) {
      await elegirProveedor(m, panel());
      m.ctl
        .expectOne(
          (r) =>
            r.url === `${API}/com/recepciones` &&
            r.params.get('proveedorId') === 'pv-1' &&
            r.params.get('sinDocumento') === 'true',
        )
        .flush(
          pagina([
            {
              id: 're-1',
              folio: 'R-0001',
              compraId: 'cp-1',
              compraFolio: 'C-0001',
              proveedor: { id: 'pv-1', nombre: 'Proveedor de prueba' },
              importeRecibido: 1000,
              creadoEn: '2026-12-01T09:00:00-06:00',
            },
          ]),
        );
      await m.esperar();
      escribir(campoPorEtiqueta(panel(), 'Folio del proveedor'), 'F-100');
      escribir(campoPorEtiqueta(panel(), 'Fecha del documento'), '2026-12-01');
      escribir(campoPorEtiqueta(panel(), 'Vence'), '2026-12-31');
      escribir(campoPorEtiqueta(panel(), 'Subtotal'), '1000.37');
      escribir(campoPorEtiqueta(panel(), 'Impuestos'), '160.06');
      await m.esperar();
      activar(panel().querySelector('[data-origen]') as HTMLElement);
      await m.esperar();
    },
    peticion: {
      metodo: 'POST',
      url: `${API}/com/documentos-proveedor`,
      cuerpo: {
        tipo: 'factura',
        proveedorId: 'pv-1',
        folioProveedor: 'F-100',
        fechaDocumento: '2026-12-01',
        vence: '2026-12-31',
        subtotal: 1000.37,
        impuestos: 160.06,
        origenes: [{ tipo: 'com.recepcion', id: 're-1' }],
      },
    },
    envio: 'Registrar documento',
  },
  {
    nombre: 'compra directa',
    async montar() {
      const m = await montarPantalla(Compras, PERMISOS_COM_TODOS, {
        url: COMPRAS_LISTA,
        filas: [],
      });
      return { m, abre: boton(m.el, 'Registrar compra') as HTMLButtonElement };
    },
    async alAbrir() {
      /* no pide nada al abrir */
    },
    orden: [
      'css:app-selector-tercero input',
      'Documento del proveedor',
      'Fecha del documento',
      'Observaciones',
      'css:app-selector-concepto input',
      'Cantidad',
      'Costo unitario sin IVA',
      'btn:Agregar producto',
    ],
    async llenar(m) {
      await llenarCompra(m);
    },
    peticion: {
      metodo: 'POST',
      url: `${COM}/compras`,
      cuerpo: {
        proveedorId: 'pv-1',
        documentoProveedor: 'F-100',
        lineas: [
          { conceptoId: 'c-1', cantidad: 10, costoUnitario: 12.37 },
          { conceptoId: 'c-2', cantidad: 4, costoUnitario: 30.41 },
        ],
      },
    },
    envio: 'Registrar',
  },
  {
    nombre: 'compra directa con recepción inmediata',
    async montar() {
      const m = await montarPantalla(Compras, PERMISOS_COM_TODOS, {
        url: COMPRAS_LISTA,
        filas: [],
      });
      return { m, abre: boton(m.el, 'Registrar compra') as HTMLButtonElement };
    },
    async alAbrir() {
      /* no pide nada al abrir */
    },
    orden: ['css:app-selector-tercero input', 'Documento del proveedor', 'Fecha del documento'],
    async llenar(m) {
      await llenarCompra(m);
      const opcion = Array.from(panel().querySelectorAll<HTMLElement>('[role="radio"]')).find((r) =>
        r.textContent?.includes('Registrar y recibir'),
      ) as HTMLElement;
      activar(opcion);
      await m.esperar();
      const recibidas = panel().querySelectorAll('[data-recibida-linea]');
      const danadas = panel().querySelectorAll('[data-danada-linea]');
      escribir(recibidas[0], '8.25');
      escribir(danadas[0], '2.5');
      escribir(recibidas[1], '3.5');
      await m.esperar();
    },
    peticion: {
      metodo: 'POST',
      url: `${COM}/compras`,
      cuerpo: {
        proveedorId: 'pv-1',
        documentoProveedor: 'F-100',
        recepcionInmediata: {
          lineas: [
            { cantidadRecibida: 8.25, cantidadDanada: 2.5 },
            { cantidadRecibida: 3.5, cantidadDanada: 0 },
          ],
        },
      },
    },
    envio: 'Registrar',
  },
  {
    nombre: 'corrección de una recepción',
    async montar() {
      const m = await conDetalle();
      return { m, abre: panel().querySelector('[data-corregir]') as HTMLButtonElement };
    },
    alAbrir: motivosAlAbrir('correccionRecepcion'),
    orden: [
      'css:[data-recibida-correcta]',
      'css:[data-danada-correcta]',
      'sel:Motivo de la corrección',
    ],
    async llenar(m) {
      escribir(panel().querySelector('[data-recibida-correcta]'), '5.5');
      await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba uno');
    },
    peticion: {
      metodo: 'POST',
      url: `${COM}/recepciones/rc-1/corregir`,
      cuerpo: {
        motivoId: 'mo-1',
        lineas: [
          { recepcionLineaId: 'rl-1', cantidadRecibidaCorrecta: 5.5, cantidadDanadaCorrecta: 2 },
        ],
        version: 3,
      },
    },
    envio: 'Corregir recepción',
    paneles: 1,
  },
  {
    nombre: 'devolución a proveedor',
    async montar() {
      const m = await conDetalle();
      return { m, abre: panel().querySelector('[data-devolver]') as HTMLButtonElement };
    },
    alAbrir: motivosAlAbrir('devolucionProveedor'),
    orden: [
      'css:[data-devolver-vendible]',
      'css:[data-devolver-danada]',
      'sel:Motivo de la devolución',
      'Observaciones',
    ],
    async llenar(m) {
      escribir(panel().querySelector('[data-devolver-vendible]'), '1.5');
      escribir(panel().querySelector('[data-devolver-danada]'), '1.25');
      await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba uno');
    },
    peticion: {
      metodo: 'POST',
      url: `${COM}/devoluciones`,
      cuerpo: {
        recepcionId: 'rc-1',
        motivoId: 'mo-1',
        lineas: [
          { recepcionLineaId: 'rl-1', cantidad: 1.5, origen: 'vendible' },
          { recepcionLineaId: 'rl-1', cantidad: 1.25, origen: 'danada' },
        ],
      },
    },
    envio: 'Devolver al proveedor',
    paneles: 1,
  },
  {
    nombre: 'producto del proveedor',
    async montar() {
      const m = await montarPantalla(
        ProductosProveedor,
        ['com.compra.registrar', 'ter.tercero.consultar', 'cat.producto.consultar'],
        { url: `${COM}/productos-proveedor?pagina=1&tamano=50`, filas: [] },
      );
      return { m, abre: boton(m.el, 'Agregar producto') as HTMLButtonElement };
    },
    async alAbrir() {
      /* no pide nada al abrir */
    },
    orden: [
      'css:app-selector-tercero input',
      'css:app-selector-concepto input',
      'Código del proveedor',
      'css:[data-principal]',
    ],
    async llenar(m) {
      await elegirProveedor(m, panel());
      escribir(panel().querySelector('app-selector-concepto ui-busqueda input'), 'COD');
      await esperarMs(400);
      await m.esperar();
      m.ctl
        .expectOne(`${API}/cat/conceptos?pagina=1&tamano=20&q=COD`)
        .flush(pagina([CONCEPTO_A], 20));
      await m.esperar();
      await elegirOpcion(
        m.esperar,
        panel().querySelector('app-selector-concepto') as HTMLElement,
        'Producto',
        CONCEPTO_A.codigo,
      );
      escribir(campoPorEtiqueta(panel(), 'Código del proveedor'), 'EXT-77');
      activar(panel().querySelector('[data-principal]') as HTMLElement);
      await m.esperar();
    },
    peticion: {
      metodo: 'POST',
      url: `${COM}/productos-proveedor`,
      cuerpo: {
        proveedorId: 'pv-1',
        conceptoId: 'c-1',
        codigoProveedor: 'EXT-77',
        esPrincipal: true,
      },
    },
    envio: 'Agregar',
  },
];

describe('Teclado completo en los formularios de Compras (IT-790; diseno-interfaz.md §9, NFR-USA-01)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  for (const c of CASOS) {
    it(`${c.nombre}: se abre con Enter, Tab recorre los campos en orden, Enter envía una sola petición con las cantidades y los costos`, async () => {
      const { m, abre } = await c.montar();
      expect(abre.tagName).toBe('BUTTON');
      abre.focus();
      expect(document.activeElement).toBe(abre);
      abre.click();
      await c.alAbrir(m);
      await m.esperar();
      const p = panel();
      const controles = Array.from(p.querySelectorAll<HTMLElement>(FOCALIZABLES));
      expect(controles.length).toBeGreaterThan(2);
      expect(controles.every((x) => Number(x.getAttribute('tabindex') ?? 0) <= 0)).toBe(true);
      expect(p.querySelector('[onclick]')).toBeNull();
      // Ningún control operable se saca del orden de Tab (tabindex="-1" lo haría solo de ratón); los radios usan tabindex móvil.
      const operables = Array.from(
        p.querySelectorAll<HTMLElement>(
          'button:not([disabled]):not([role="radio"]), input:not([disabled]), [role="combobox"]',
        ),
      );
      expect(operables.filter((x) => x.getAttribute('tabindex') === '-1')).toEqual([]);
      // Orden visual: cada control esperado aparece después del anterior en el árbol.
      let previo = -1;
      for (const e of c.orden) {
        const campo = (
          e.startsWith('css:')
            ? p.querySelector(e.slice(4))
            : e.startsWith('sel:')
              ? comboDe(p, e.slice(4))
              : e.startsWith('btn:')
                ? boton(p, e.slice(4))
                : campoPorEtiqueta(p, e)
        ) as HTMLElement | null;
        expect(campo, `control «${e}»`).not.toBeNull();
        if (e.startsWith('btn:'))
          expect(campo?.tagName, `«${e}» es un button nativo`).toBe('BUTTON');
        const idx = controles.findIndex((x) => x === campo || x.contains(campo));
        expect(idx, `«${e}» es alcanzable con Tab`).toBeGreaterThan(previo);
        previo = idx;
      }
      const envio = p.querySelector('form button[type="submit"]') as HTMLButtonElement;
      expect(envio.textContent).toContain(c.envio);
      const delForm = controles.filter((x) => envio.form?.contains(x));
      expect(delForm[delForm.length - 1]).toBe(envio);
      expect(await violacionesAxe(p)).toEqual([]);
      await c.llenar(m);
      envio.focus();
      expect(document.activeElement).toBe(envio);
      envio.click();
      await m.esperar();
      const q = m.ctl.expectOne(c.peticion.url);
      expect(q.request.method).toBe(c.peticion.metodo);
      expect(q.request.body).toMatchObject(c.peticion.cuerpo);
      m.ctl.expectNone(c.peticion.url);
    });

    it(`${c.nombre}: Esc cierra sin llamar al servidor y el foco vuelve al botón que abrió`, async () => {
      const { m, abre } = await c.montar();
      abre.focus();
      abre.click();
      await c.alAbrir(m);
      await m.esperar();
      esc(panel());
      await m.esperar();
      expect(document.querySelectorAll('.ui-panel-lateral')).toHaveLength(c.paneles ?? 0);
      expect(document.activeElement).toBe(abre);
      m.ctl.expectNone((r) => r.method !== 'GET');
    });
  }

  it('recepción de una compra: Recibir lleva al lector, Tab recorre código, cantidades y «Confirmar recepción»; Enter envía una sola recepción con lo capturado', async () => {
    const m = await montarPantalla(Compras, PERMISOS_COM_TODOS, {
      url: COMPRAS_LISTA,
      filas: [COMPRA],
    });
    activar(boton(m.el, 'Ver compra CP-0001') as HTMLButtonElement);
    await m.esperar();
    m.ctl.expectOne(`${COM}/compras/cp-1`).flush(COMPRA);
    m.ctl.expectOne(RECEPCIONES).flush(pagina([], 200));
    await m.esperar();
    const recibir = panel().querySelector('[data-recibir]') as HTMLButtonElement;
    expect(recibir.tagName).toBe('BUTTON');
    activar(recibir);
    await m.esperar();
    const p = panel();
    const controles = Array.from(p.querySelectorAll<HTMLElement>(FOCALIZABLES));
    expect(controles.every((x) => Number(x.getAttribute('tabindex') ?? 0) <= 0)).toBe(true);
    expect(p.querySelector('[onclick]')).toBeNull();
    const codigo = p.querySelector('[data-lectura] input') as HTMLInputElement;
    const recibidas = Array.from(p.querySelectorAll<HTMLInputElement>('[data-recibida-linea]'));
    const danadas = Array.from(p.querySelectorAll<HTMLInputElement>('[data-danada-linea]'));
    const confirmar = p.querySelector('[data-confirmar-recepcion]') as HTMLButtonElement;
    expect(confirmar.tagName).toBe('BUTTON');
    // Orden visual: lector, luego por línea la recibida y la dañada, y al final el envío.
    const posiciones = [codigo, recibidas[0], danadas[0], recibidas[1], danadas[1], confirmar].map(
      (x) => controles.indexOf(x),
    );
    expect(posiciones.every((x) => x >= 0)).toBe(true);
    expect([...posiciones].sort((a, b) => a - b)).toEqual(posiciones);
    // El último control es el envío; las anclas de la trampa de foco del panel no son controles de la pantalla.
    const propios = controles.filter((x) => !x.classList.contains('cdk-focus-trap-anchor'));
    expect(propios[propios.length - 1]).toBe(confirmar);
    expect(await violacionesAxe(p)).toEqual([]);
    // El lector suma una pieza con Enter en el código (la búsqueda de la línea de la compra es local).
    codigo.focus();
    escribir(codigo, 'COD-001');
    (p.querySelector('[data-lectura]') as HTMLFormElement).dispatchEvent(
      new Event('submit', { bubbles: true, cancelable: true }),
    );
    await m.esperar();
    expect(recibidas[0].value).toBe('1');
    // Enter en una cantidad devuelve el foco al lector; se corrige a mano con centavos distintivos.
    for (const [campo, valor] of [
      [recibidas[0], '6.25'],
      [danadas[0], '1.5'],
      [recibidas[1], '4'],
    ] as const) {
      campo.focus();
      escribir(campo, valor);
      expect(enter(campo).defaultPrevented).toBe(true);
      expect(document.activeElement).toBe(codigo);
    }
    confirmar.focus();
    expect(document.activeElement).toBe(confirmar);
    confirmar.click();
    await m.esperar();
    const q = m.ctl.expectOne(`${COM}/compras/cp-1/recepciones`);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toMatchObject({
      lineas: [
        { compraLineaId: 'cl-1', cantidadRecibida: 6.25, cantidadDanada: 1.5 },
        { compraLineaId: 'cl-2', cantidadRecibida: 4, cantidadDanada: 0 },
      ],
    });
    m.ctl.expectNone(`${COM}/compras/cp-1/recepciones`);
  });

  it('recepción de una compra: Esc cierra el panel sin llamar al servidor y el foco vuelve al botón que lo abrió', async () => {
    const m = await montarPantalla(Compras, PERMISOS_COM_TODOS, {
      url: COMPRAS_LISTA,
      filas: [COMPRA],
    });
    const ver = boton(m.el, 'Ver compra CP-0001') as HTMLButtonElement;
    activar(ver);
    await m.esperar();
    m.ctl.expectOne(`${COM}/compras/cp-1`).flush(COMPRA);
    m.ctl.expectOne(RECEPCIONES).flush(pagina([], 200));
    await m.esperar();
    activar(panel().querySelector('[data-recibir]') as HTMLElement);
    await m.esperar();
    esc(panel());
    await m.esperar();
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
    expect(document.activeElement).toBe(ver);
    m.ctl.expectNone((r) => r.method !== 'GET');
  });
});
