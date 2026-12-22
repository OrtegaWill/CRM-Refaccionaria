import { TestRequest } from '@angular/common/http/testing';
import type { HttpTestingController } from '@angular/common/http/testing';
import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { elegirOpcion } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { ConfiguracionFiscal } from './configuracion-fiscal';
import { EstadoFiscal } from './estado-fiscal';

/**
 * Teclado completo en los formularios de Fiscal (IT-793; diseno-interfaz.md §7 y §9, NFR-USA-01). Misma tabla de casos que
 * `inventarios/teclado.spec.ts` (IT-030), `credito/teclado.spec.ts` (IT-789) y `compras/teclado.spec.ts` (IT-790). Datos
 * inventados (RFC, claves y archivos de relleno de un byte); sin cambios de producto. Enter sobre un botón nativo es su clic:
 * el envío se hace con el foco en el botón. Enter en los campos de búsqueda de claves sí tiene su propio manejador y se prueba
 * con un evento de teclado. Sin esperas fijas: la pantalla se asienta con `asentar` y nada usa temporizadores propios.
 */
const F = `${API}/fis`;
const DOC = `${API}/ven/documentos/d-1`;
const FOCALIZABLES =
  'button:not([disabled]), input:not([disabled]):not([type="hidden"]), [role="combobox"], [tabindex]:not([tabindex="-1"])';
const OPERABLES =
  'button:not([disabled]):not([role="radio"]), input:not([disabled]), [role="combobox"]';

/** El panel que está arriba (el de datos fiscales se abre sobre el diálogo de facturar). */
const panel = () => {
  const todos = document.querySelectorAll('.ui-panel-lateral');
  return todos[todos.length - 1] as HTMLElement;
};
const dialogo = () => document.querySelector('.ui-dialogo') as HTMLElement;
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
/** Activa un control como la barra espaciadora o Enter: con foco y clic nativo. */
const activar = (el: HTMLElement) => {
  el.focus();
  expect(document.activeElement).toBe(el);
  el.click();
};
function elegirArchivo(entrada: Element, archivo: File) {
  (entrada as HTMLElement).focus();
  expect(document.activeElement).toBe(entrada);
  Object.defineProperty(entrada, 'files', { configurable: true, value: [archivo] });
  entrada.dispatchEvent(new Event('change', { bubbles: true }));
}

// Datos inventados: ninguna clave es del SAT ni de un negocio real.
const EMISOR = {
  rfc: 'AAA010101AAA',
  nombre: 'EMPRESA FICTICIA',
  regimenFiscal: 'R-1',
  ambiente: 'pruebas',
  colaDetenida: false,
  version: 3,
};
const NO_EXISTE = [
  { codigo: 'core.no_existe', mensaje: 'x' },
  { status: 404, statusText: 'x' },
] as const;
const VENTA = {
  id: 'd-1',
  folio: 'V-001',
  estado: 'confirmado',
  cliente: { id: 't-1', nombre: 'Cliente ficticio' },
  vendedor: { id: 'u-1', nombre: 'Vendedor ficticio' },
  moneda: 'MXN',
  total: 2417.63,
  saldoPorPagar: 0,
  aCredito: false,
  lineas: [],
  version: 4,
};
const RECEPTOR = {
  terceroId: 't-1',
  rfc: 'AAA010101AAA',
  nombre: 'CLIENTE FICTICIO',
  regimenFiscal: 'R-1',
  codigoPostal: '00000',
  usoHabitual: 'U-1',
  version: 7,
};
const LISTA = {
  lista: true,
  faltantes: [],
  ambiente: 'pruebas',
  cola: { detenida: false, pendientes: 0, porConfirmar: 0 },
};
const PREPARACION = { ...LISTA, lista: false, faltantes: [], certificadoVence: null };
const CATALOGOS = {
  versionId: 'v-1',
  nombreArchivo: 'catalogo-ficticio.xls',
  publicadoEn: '2026-01-01',
  catalogos: [],
};
const REVISION = { puedeFacturar: true, impedimentos: [], conceptos: [], totalDocumento: 10 };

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
  /** Captura lo mínimo para que el envío salga. */
  llenar(m: Montada): Promise<void>;
  peticion: { metodo: string; url: string; cuerpo: (q: TestRequest) => void };
  /** Texto del botón de envío. */
  envio: string;
  /** Dónde vive el formulario: el panel de arriba (por omisión) o el diálogo de facturar. */
  contenedor?: () => HTMLElement;
  /** Superposiciones que quedan abiertas al cerrar con Esc: [paneles, diálogos]. */
  quedan?: [number, number];
}

async function montarConfiguracion(pestana: string | null): Promise<Montada> {
  const ctl = configurar();
  await conSesion(
    ctl,
    permisos('fis.emisor.administrar', 'fis.clave.administrar', 'cat.producto.consultar'),
  );
  const f = TestBed.createComponent(ConfiguracionFiscal);
  f.detectChanges();
  await asentar(f);
  ctl.expectOne(`${F}/preparacion`).flush(PREPARACION);
  ctl.expectOne(`${F}/catalogos`).flush(CATALOGOS);
  await asentar(f);
  ctl.expectOne(`${F}/emisor`).flush(EMISOR);
  ctl.expectOne(`${F}/sucursal`).flush(...NO_EXISTE);
  await asentar(f);
  const el = f.nativeElement as HTMLElement;
  if (pestana) {
    Array.from(el.querySelectorAll<HTMLElement>('[role="tab"]'))
      .find((x) => x.textContent?.trim() === pestana)!
      .click();
    await asentar(f);
  }
  return { ctl, el, esperar: () => asentar(f) };
}

@Component({
  imports: [EstadoFiscal],
  template: `<app-estado-fiscal documentoId="d-1" [facturable]="facturable()" />`,
})
class Anfitrion {
  readonly facturable = signal(true);
}

/** La venta con su botón «Facturar» a la vista; el diálogo aún no se abre. */
async function montarVenta(): Promise<Montada> {
  const ctl = configurar([], { banderas: { fis: true } });
  await conSesion(
    ctl,
    permisos('fis.factura.emitir', 'fis.comprobante.consultar', 'ven.venta.crear'),
  );
  const f = TestBed.createComponent(Anfitrion);
  await asentar(f);
  ctl.expectOne(`${F}/documentos/d-1`).flush({ documentoId: 'd-1', amparado: false });
  await asentar(f);
  return { ctl, el: f.nativeElement as HTMLElement, esperar: () => asentar(f) };
}

/** Lo que el diálogo de facturar pide al abrirse, con el receptor ya capturado. */
async function alAbrirFacturar(m: Montada) {
  await m.esperar();
  m.ctl.expectOne(`${F}/preparacion`).flush(LISTA);
  m.ctl.expectOne(DOC).flush(VENTA);
  await m.esperar();
  m.ctl.expectOne(`${F}/receptores/t-1`).flush(RECEPTOR);
  await m.esperar();
  m.ctl.expectOne({ method: 'POST', url: `${F}/comprobantes/revisar` }).flush(REVISION);
  await m.esperar();
}

const CATEGORIA = { id: 'cat-1', clave: 'FRE', nombre: 'Frenos', activo: true, version: 1 };

const CASOS: Caso[] = [
  {
    nombre: 'certificado de sello',
    async montar() {
      const m = await montarConfiguracion('Certificados');
      m.ctl.expectOne(`${F}/emisor/certificados`).flush({ datos: [] });
      await m.esperar();
      return { m, abre: m.el.querySelector('[data-cargar]') as HTMLButtonElement };
    },
    async alAbrir() {
      /* no pide nada al abrir */
    },
    orden: [
      'Certificado (.cer)',
      'Llave privada (.key)',
      'Contraseña de la llave',
      'css:[data-es-de-sello]',
    ],
    async llenar(m) {
      // Archivos de relleno de un byte: ningún certificado, llave ni contraseña reales.
      elegirArchivo(panel().querySelector('[data-cer]')!, new File(['c'], 'prueba.cer'));
      elegirArchivo(panel().querySelector('[data-key]')!, new File(['k'], 'prueba.key'));
      escribir(campoPorEtiqueta(panel(), 'Contraseña de la llave'), 'secreto-ficticio');
      activar(panel().querySelector<HTMLElement>('[data-es-de-sello]')!);
      await m.esperar();
    },
    peticion: {
      metodo: 'POST',
      url: `${F}/emisor/certificados`,
      cuerpo(q) {
        const cuerpo = q.request.body as FormData;
        expect((cuerpo.get('cer') as File).name).toBe('prueba.cer');
        expect((cuerpo.get('key') as File).name).toBe('prueba.key');
        expect(cuerpo.get('contrasena')).toBe('secreto-ficticio');
        expect(cuerpo.get('esDeSello')).toBe('true');
      },
    },
    envio: 'Cargar certificado',
  },
  {
    nombre: 'clave del SAT de una categoría',
    async montar() {
      const m = await montarConfiguracion('Claves');
      m.ctl.expectOne(`${F}/claves-concepto`).flush({ datos: [] });
      m.ctl.expectOne(`${F}/claves-concepto/faltantes`).flush({ faltantes: [] });
      await m.esperar();
      return { m, abre: m.el.querySelector('[data-asignar]') as HTMLButtonElement };
    },
    async alAbrir(m) {
      await m.esperar();
      m.ctl.expectOne((r) => r.url === `${API}/cat/categorias`).flush(pagina([CATEGORIA], 200));
      await m.esperar();
    },
    orden: [
      'sel:Categoría',
      'Clave de producto o servicio',
      'btn:Buscar en el catálogo: Clave de producto o servicio',
      'Clave de unidad (opcional)',
      'Objeto de impuesto (opcional)',
    ],
    async llenar(m) {
      await elegirOpcion(m.esperar, panel(), 'Categoría', 'FRE');
      escribir(campoPorEtiqueta(panel(), 'Clave de producto o servicio'), 'P-1');
      escribir(campoPorEtiqueta(panel(), 'Clave de unidad (opcional)'), 'U-1');
      await m.esperar();
    },
    peticion: {
      metodo: 'PUT',
      url: `${F}/claves-concepto`,
      cuerpo: (q) =>
        expect(q.request.body).toEqual({
          alcance: 'categoria',
          categoriaId: 'cat-1',
          claveProducto: 'P-1',
          claveUnidad: 'U-1',
          objetoImpuesto: null,
        }),
    },
    envio: 'Guardar clave',
  },
  {
    nombre: 'correspondencia de un impuesto con el SAT',
    async montar() {
      const m = await montarConfiguracion('Impuestos');
      m.ctl.expectOne(`${F}/impuestos`).flush({ datos: [] });
      m.ctl
        .expectOne(`${API}/cat/impuestos?pagina=1&tamano=200&activo=true`)
        .flush(pagina([{ id: 'i-1', clave: 'IMP', nombre: 'Ficticio', tasa: 7.5, activo: true }]));
      await m.esperar();
      return { m, abre: boton(m.el, 'Capturar IMP') as HTMLButtonElement };
    },
    async alAbrir() {
      /* no pide nada al abrir */
    },
    orden: [
      'Impuesto del SAT',
      'btn:Buscar en el catálogo: Impuesto del SAT',
      'Tipo de factor',
      'btn:Buscar en el catálogo: Tipo de factor',
      'Tasa o cuota',
    ],
    async llenar(m) {
      escribir(campoPorEtiqueta(panel(), 'Impuesto del SAT'), 'I-1');
      escribir(campoPorEtiqueta(panel(), 'Tipo de factor'), 'Factor');
      escribir(campoPorEtiqueta(panel(), 'Tasa o cuota'), '0.075000');
      await m.esperar();
    },
    peticion: {
      metodo: 'PUT',
      url: `${F}/impuestos`,
      cuerpo: (q) =>
        expect(q.request.body).toEqual({
          impuestoClave: 'IMP',
          tasa: 7.5,
          impuestoSat: 'I-1',
          tipoFactor: 'Factor',
          tasaOCuota: 0.075,
        }),
    },
    envio: 'Guardar',
  },
  {
    nombre: 'datos fiscales del receptor (desde «Editar datos fiscales» de facturar)',
    async montar() {
      const m = await montarVenta();
      activar(boton(m.el, 'Facturar') as HTMLButtonElement);
      await alAbrirFacturar(m);
      return { m, abre: dialogo().querySelector('[data-editar-datos]') as HTMLButtonElement };
    },
    async alAbrir(m) {
      await m.esperar();
      m.ctl.expectOne(`${F}/receptores/t-1`).flush(RECEPTOR);
      await m.esperar();
    },
    orden: [
      'RFC',
      'Nombre o razón social',
      'Régimen fiscal',
      'btn:Buscar en el catálogo: Régimen fiscal',
      'Código postal fiscal',
      'Uso del CFDI habitual (opcional)',
      'Correo (opcional)',
    ],
    async llenar(m) {
      escribir(campoPorEtiqueta(panel(), 'RFC'), 'ccc010101cc3');
      escribir(campoPorEtiqueta(panel(), 'Nombre o razón social'), 'CLIENTE FICTICIO DOS');
      escribir(campoPorEtiqueta(panel(), 'Correo (opcional)'), 'cliente@ejemplo.test');
      await m.esperar();
    },
    peticion: {
      metodo: 'PUT',
      url: `${F}/receptores/t-1`,
      cuerpo: (q) =>
        expect(q.request.body).toEqual({
          rfc: 'CCC010101CC3',
          nombre: 'CLIENTE FICTICIO DOS',
          regimenFiscal: 'R-1',
          codigoPostal: '00000',
          usoHabitual: 'U-1',
          correo: 'cliente@ejemplo.test',
          version: 7,
        }),
    },
    envio: 'Guardar datos fiscales',
    quedan: [0, 1],
  },
  {
    nombre: 'facturar una venta',
    async montar() {
      const m = await montarVenta();
      return { m, abre: boton(m.el, 'Facturar') as HTMLButtonElement };
    },
    alAbrir: alAbrirFacturar,
    orden: [
      'btn:Editar datos fiscales',
      'Uso del CFDI',
      'btn:Buscar en el catálogo: Uso del CFDI',
      'btn:Cancelar',
    ],
    async llenar() {
      /* el uso habitual del receptor ya viene capturado: se factura con él */
      expect(campoPorEtiqueta(dialogo(), 'Uso del CFDI')!.value).toBe('U-1');
    },
    peticion: {
      metodo: 'POST',
      url: `${F}/comprobantes`,
      cuerpo: (q) =>
        expect(q.request.body).toMatchObject({
          documentoId: 'd-1',
          usoCfdi: 'U-1',
          versionDocumento: 4,
          versionReceptor: 7,
        }),
    },
    envio: 'Facturar',
    contenedor: dialogo,
  },
];

describe('Teclado completo en los formularios de Fiscal (IT-793; diseno-interfaz.md §9, NFR-USA-01)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  for (const c of CASOS) {
    it(`${c.nombre}: se abre con Enter, Tab recorre los campos en orden, Enter envía una sola petición con lo capturado`, async () => {
      const { m, abre } = await c.montar();
      expect(abre.tagName).toBe('BUTTON');
      abre.focus();
      expect(document.activeElement).toBe(abre);
      abre.click();
      await c.alAbrir(m);
      await m.esperar();
      const p = (c.contenedor ?? panel)();
      const controles = Array.from(p.querySelectorAll<HTMLElement>(FOCALIZABLES));
      expect(controles.length).toBeGreaterThan(2);
      expect(controles.every((x) => Number(x.getAttribute('tabindex') ?? 0) <= 0)).toBe(true);
      expect(p.querySelector('[onclick]')).toBeNull();
      // Ningún control operable se saca del orden de Tab (tabindex="-1" lo haría solo de ratón).
      expect(
        Array.from(p.querySelectorAll<HTMLElement>(OPERABLES)).filter(
          (x) => x.getAttribute('tabindex') === '-1',
        ),
      ).toEqual([]);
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
      const envio = p.querySelector('form button[type="submit"]') as HTMLButtonElement | null;
      expect(envio, 'el envío es un button nativo de tipo submit').not.toBeNull();
      expect(envio!.tagName).toBe('BUTTON');
      expect(envio!.textContent).toContain(c.envio);
      const delForm = controles.filter((x) => envio!.form?.contains(x));
      expect(delForm[delForm.length - 1]).toBe(envio);
      expect(await violacionesAxe(p)).toEqual([]);
      await c.llenar(m);
      envio!.focus();
      expect(document.activeElement).toBe(envio);
      envio!.click();
      await m.esperar();
      const q = m.ctl.expectOne(c.peticion.url);
      expect(q.request.method).toBe(c.peticion.metodo);
      c.peticion.cuerpo(q);
      m.ctl.expectNone(c.peticion.url);
    });

    it(`${c.nombre}: Esc cierra sin llamar al servidor y el foco vuelve al botón que abrió`, async () => {
      const { m, abre } = await c.montar();
      abre.focus();
      abre.click();
      await c.alAbrir(m);
      await m.esperar();
      const p = (c.contenedor ?? panel)();
      // Ningún operable fuera de Tab, también en este recorrido.
      expect(
        Array.from(p.querySelectorAll<HTMLElement>(OPERABLES)).filter(
          (x) => x.getAttribute('tabindex') === '-1',
        ),
      ).toEqual([]);
      esc(c.contenedor ? (panel() ?? p) : p);
      await m.esperar();
      const [paneles, dialogos] = c.quedan ?? [0, 0];
      expect(document.querySelectorAll('.ui-panel-lateral')).toHaveLength(paneles);
      expect(document.querySelectorAll('.ui-dialogo')).toHaveLength(dialogos);
      expect(document.activeElement).toBe(abre);
      m.ctl.expectNone((r) => r.method !== 'GET');
    });
  }

  it('clave de un concepto: Enter en «Buscar concepto» consulta el catálogo y no envía el formulario', async () => {
    const m = await montarConfiguracion('Claves');
    m.ctl.expectOne(`${F}/claves-concepto`).flush({ datos: [] });
    m.ctl.expectOne(`${F}/claves-concepto/faltantes`).flush({ faltantes: [] });
    await m.esperar();
    activar(m.el.querySelector('[data-asignar]') as HTMLElement);
    await m.esperar();
    m.ctl.expectOne((r) => r.url === `${API}/cat/categorias`).flush(pagina([CATEGORIA], 200));
    await m.esperar();
    // El alcance «Concepto» se elige con su botón de opción, que es nativo y alcanzable con el teclado.
    const opcion = Array.from(panel().querySelectorAll<HTMLElement>('[role="radio"]')).find((r) =>
      r.textContent?.includes('Concepto'),
    ) as HTMLElement;
    expect(opcion.tagName).toBe('BUTTON');
    activar(opcion);
    await m.esperar();
    const campo = campoPorEtiqueta(panel(), 'Buscar concepto');
    expect(campo).not.toBeNull();
    expect(campo!.getAttribute('tabindex')).not.toBe('-1');
    escribir(campo, 'ficticio');
    expect(enter(campo).defaultPrevented).toBe(true);
    await m.esperar();
    const q = m.ctl.expectOne((r) => r.url === `${API}/cat/conceptos`);
    expect(q.request.params.get('q')).toBe('ficticio');
    q.flush(pagina([], 20));
    await m.esperar();
    m.ctl.expectNone((r) => r.method !== 'GET');
    expect(
      Array.from(panel().querySelectorAll<HTMLElement>(OPERABLES)).filter(
        (x) => x.getAttribute('tabindex') === '-1',
      ),
    ).toEqual([]);
  });

  it('clave del SAT: «Buscar» abre el catálogo con el teclado, Enter consulta una vez sin enviar y «Elegir» llena el campo', async () => {
    const m = await montarConfiguracion('Impuestos');
    m.ctl.expectOne(`${F}/impuestos`).flush({ datos: [] });
    m.ctl
      .expectOne(`${API}/cat/impuestos?pagina=1&tamano=200&activo=true`)
      .flush(pagina([{ id: 'i-1', clave: 'IMP', nombre: 'Ficticio', tasa: 7.5, activo: true }]));
    await m.esperar();
    activar(boton(m.el, 'Capturar IMP') as HTMLElement);
    await m.esperar();
    const buscar = boton(panel(), 'Buscar en el catálogo: Impuesto del SAT') as HTMLButtonElement;
    expect(buscar.tagName).toBe('BUTTON');
    activar(buscar);
    await m.esperar();
    m.ctl
      .expectOne((r) => r.url.endsWith('/core/sesiones/contexto'))
      .flush({
        empresa: { id: 'e-1', nombre: 'Empresa de ejemplo' },
        sucursal: {
          id: 's-1',
          codigo: 'CEN',
          nombre: 'Centro',
          zonaHoraria: 'America/Mexico_City',
        },
      });
    await m.esperar();
    const texto = campoPorEtiqueta(panel(), 'Texto a buscar (Impuesto del SAT)');
    expect(texto).not.toBeNull();
    escribir(texto, 'ficticio');
    expect(enter(texto).defaultPrevented).toBe(true);
    await m.esperar();
    const q = m.ctl.expectOne((r) => r.url === `${F}/catalogos/c_Impuesto`);
    expect(q.request.params.get('q')).toBe('ficticio');
    q.flush(pagina([{ clave: 'I-9', descripcion: 'Impuesto ficticio' }], 20));
    await m.esperar();
    m.ctl.expectNone((r) => r.method !== 'GET');
    expect(
      Array.from(panel().querySelectorAll<HTMLElement>(OPERABLES)).filter(
        (x) => x.getAttribute('tabindex') === '-1',
      ),
    ).toEqual([]);
    activar(boton(panel(), 'Elegir I-9') as HTMLElement);
    await m.esperar();
    expect(campoPorEtiqueta(panel(), 'Impuesto del SAT')!.value).toBe('I-9');
  });
});
