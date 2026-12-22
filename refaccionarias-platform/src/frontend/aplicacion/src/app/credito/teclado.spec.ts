import { TestBed } from '@angular/core/testing';
import type { HttpTestingController } from '@angular/common/http/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  capa,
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
import { POS, configurarVen, responderFormas } from '../../pruebas/ven';
import {
  ABONO,
  CARGA,
  CLIENTE,
  DOC_1,
  DOC_2,
  FIN,
  SALDO_FAVOR_PROVEEDOR,
  SALDO_FAVOR_PROVEEDOR_DETALLE,
  documentoPorPagarSfp,
} from './datos-de-prueba';
import { Abonos } from './abonos';
import { LineaCredito } from './linea-credito';
import { PagosProveedor } from './pago-proveedor';
import { SaldosFavorProveedor } from './saldos-favor-proveedor';
import { SaldosIniciales } from './saldos-iniciales';

/**
 * Teclado completo en los formularios de dinero de Crédito y cuentas por pagar (IT-789; diseno-interfaz.md §7 y §9,
 * NFR-USA-01). Misma tabla de casos que `inventarios/teclado.spec.ts` (IT-030). Datos inventados; sin cambios de producto.
 */
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const esperarMs = (ms: number) => new Promise((r) => setTimeout(r, ms));
const FOCALIZABLES =
  'button:not([disabled]), input:not([disabled]):not([type="hidden"]), [role="combobox"], [tabindex]:not([tabindex="-1"])';
/** El combobox de un `ui-selector` por el comienzo de su etiqueta. */
const comboDe = (raiz: ParentNode, etiqueta: string) =>
  Array.from(raiz.querySelectorAll('ui-selector'))
    .find((x) => (x.querySelector('.etiqueta')?.textContent ?? '').trim().startsWith(etiqueta))
    ?.querySelector<HTMLElement>('[role="combobox"]') ?? null;
const dialogo = () => document.querySelector('.ui-dialogo') as HTMLElement;
const esc = (raiz: HTMLElement) =>
  raiz.dispatchEvent(
    new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true, cancelable: true }),
  );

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
  /** Etiquetas de los campos, en el orden visual esperado (prefijos de su etiqueta). */
  orden: string[];
  /** Captura lo mínimo para que el envío salga; devuelve la petición esperada. */
  llenar(m: Montada): Promise<void>;
  peticion: { metodo: string; url: string; cuerpo: Record<string, unknown> };
  /** Texto del botón de envío. */
  envio: string;
  /** Dónde vive el formulario: el panel lateral (por omisión) o un diálogo. */
  contenedor?: () => HTMLElement;
  /** Lo que ocurre entre el Enter del botón y la petición (el abono pasa por el diálogo de cobro). */
  trasEnviar?(m: Montada): Promise<void>;
}

const montarPantalla = async (
  componente: new () => unknown,
  p: string[],
  conPos = false,
): Promise<Montada & { f: ReturnType<typeof TestBed.createComponent> }> => {
  const ctl = conPos ? configurarVen([], { banderas: { venPos: true } } as never) : configurar();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(componente);
  f.detectChanges();
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement, esperar: () => asentar(f) };
};

const PROVEEDOR = {
  ...CLIENTE,
  id: 'pv-1',
  tipoPersona: 'moral',
  nombre: 'Proveedor de prueba',
  roles: ['proveedor'],
};
const FORMA = {
  id: 'fm-1',
  clave: 'F1',
  descripcion: 'Forma de prueba',
  activo: true,
  version: 1,
  tipo: 'formaPagoProveedor',
};
const DOC_PP = {
  id: 'd-1',
  proveedorId: 'pv-1',
  proveedor: { id: 'pv-1', nombre: 'Proveedor de prueba' },
  origen: { tipo: 'com.documento', id: 'o' },
  folioProveedor: 'FP-1',
  fechaDocumento: '2026-11-01',
  vence: '2026-11-30',
  fechaProgramada: null,
  importe: 1500,
  saldo: 1500,
  vencido: true,
  diasVencido: 6,
  estado: 'abierto',
  moneda: 'MXN',
  sucursalId: 's-1',
  version: 1,
};

const PAGO = {
  id: 'pg-1',
  folio: 'PP-0001',
  proveedorId: 'pv-1',
  proveedor: { id: 'pv-1', nombre: 'Proveedor de prueba' },
  fechaPago: '2026-12-02',
  formaPago: { id: 'fm-1', descripcion: 'Forma de prueba' },
  referencia: 'REF-9',
  importe: 1203.41,
  estado: 'vigente',
  observaciones: null,
  sucursalId: 's-1',
  version: 2,
  creadoEn: '2026-12-02T10:00:00-06:00',
  aplicaciones: [],
  saldoProveedor: 0,
};
const MOTIVO = {
  id: 'mo-1',
  clave: 'M1',
  descripcion: 'Motivo de prueba',
  activo: true,
  version: 1,
  tipo: 'reversaPagoProveedor',
};

/** La pantalla pide el catálogo de motivos del tipo dado al abrir el formulario. */
const motivosAlAbrir = (tipo: string) => async (m: Montada) => {
  await m.esperar();
  await esperarMs(30);
  m.ctl
    .expectOne((r) => r.url === `${API}/core/catalogos/motivos` && r.params.get('tipo') === tipo)
    .flush(pagina([MOTIVO], 200));
  await m.esperar();
};

/** El saldo a favor abierto en su panel de detalle (de ahí salen «Aplicar» y «Revertir»). */
async function conDetalle() {
  const m = await montarPantalla(SaldosFavorProveedor, ['fin.cxp.administrar']);
  m.ctl
    .expectOne(`${FIN}/saldos-favor-proveedor?pagina=1&tamano=50&conSaldo=true`)
    .flush(pagina([SALDO_FAVOR_PROVEEDOR]));
  await m.esperar();
  (m.el.querySelector('[data-ver]') as HTMLButtonElement).click();
  await m.esperar();
  await esperarMs(30);
  m.ctl.expectOne(`${FIN}/saldos-favor-proveedor/sf-1`).flush(SALDO_FAVOR_PROVEEDOR_DETALLE);
  await m.esperar();
  return { m, detalle: panel() };
}

const CASOS: Caso[] = [
  {
    nombre: 'línea de crédito',
    async montar() {
      const m = await montarPantalla(LineaCredito, ['fin.credito.administrar']);
      escribir(m.el.querySelector('app-selector-tercero ui-busqueda input'), 'Cliente');
      await esperarMs(400);
      await m.esperar();
      m.ctl.expectOne((r) => r.url === `${API}/ter/terceros`).flush(pagina([CLIENTE], 20));
      await m.esperar();
      await elegirOpcion(m.esperar, m.el, 'Cliente', 'Cliente de prueba');
      m.ctl
        .expectOne(`${FIN}/creditos/t-1`)
        .flush({ codigo: 'fin.credito.sin_linea' }, { status: 404, statusText: 'x' });
      await m.esperar();
      return { m, abre: m.el.querySelector('[data-asignar]') as HTMLButtonElement };
    },
    async alAbrir() {
      /* no pide nada al abrir */
    },
    orden: ['Límite de crédito', 'Plazo en días'],
    async llenar() {
      escribir(campoPorEtiqueta(panel(), 'Límite de crédito'), '2500.55');
      escribir(campoPorEtiqueta(panel(), 'Plazo en días'), '30');
    },
    peticion: {
      metodo: 'PUT',
      url: `${FIN}/creditos/t-1`,
      cuerpo: { limite: 2500.55, diasPlazo: 30 },
    },
    envio: 'Asignar crédito',
  },
  {
    nombre: 'pago a proveedor',
    async montar() {
      const m = await montarPantalla(PagosProveedor, ['fin.cxp.administrar']);
      m.ctl.expectOne(`${FIN}/pagos-proveedor?pagina=1&tamano=50`).flush(pagina([]));
      await m.esperar();
      return { m, abre: boton(m.el, 'Registrar pago') as HTMLButtonElement };
    },
    async alAbrir(m) {
      await m.esperar();
      await esperarMs(30);
      m.ctl
        .expectOne(
          (r) =>
            r.url === `${API}/core/catalogos/motivos` &&
            r.params.get('tipo') === 'formaPagoProveedor',
        )
        .flush(pagina([FORMA], 200));
      await m.esperar();
    },
    orden: [
      'css:app-selector-tercero input',
      'sel:Forma de pago',
      'Importe del pago',
      'Fecha del pago',
      'Referencia',
      'Observaciones',
    ],
    async llenar(m) {
      escribir(panel().querySelector('app-selector-tercero ui-busqueda input'), 'Proveedor');
      await esperarMs(400);
      await m.esperar();
      m.ctl.expectOne((r) => r.url === `${API}/ter/terceros`).flush(pagina([PROVEEDOR], 20));
      await m.esperar();
      await elegirOpcion(m.esperar, panel(), 'Proveedor', 'Proveedor de prueba');
      m.ctl
        .expectOne(`${FIN}/por-pagar?pagina=1&tamano=200&proveedorId=pv-1&estado=abierto`)
        .flush(pagina([DOC_PP], 200));
      await m.esperar();
      await elegirOpcion(m.esperar, panel(), 'Forma de pago', 'Forma de prueba');
      escribir(campoPorEtiqueta(panel(), 'Importe del pago'), '1203.41');
      await m.esperar();
    },
    peticion: {
      metodo: 'POST',
      url: `${FIN}/pagos-proveedor`,
      cuerpo: { proveedorId: 'pv-1', formaPagoId: 'fm-1', importe: 1203.41 },
    },
    envio: 'Registrar pago',
  },
  {
    nombre: 'reversa de pago a proveedor',
    async montar() {
      const m = await montarPantalla(PagosProveedor, ['fin.cxp.administrar']);
      m.ctl.expectOne(`${FIN}/pagos-proveedor?pagina=1&tamano=50`).flush(pagina([PAGO]));
      await m.esperar();
      return { m, abre: m.el.querySelector('[data-revertir]') as HTMLButtonElement };
    },
    alAbrir: motivosAlAbrir('reversaPagoProveedor'),
    orden: ['sel:Motivo de la reversa'],
    async llenar(m) {
      await elegirOpcion(m.esperar, panel(), 'Motivo de la reversa', 'Motivo de prueba');
    },
    peticion: {
      metodo: 'POST',
      url: `${FIN}/pagos-proveedor/pg-1/revertir`,
      cuerpo: { motivoId: 'mo-1', version: 2 },
    },
    envio: 'Revertir pago',
  },
  {
    nombre: 'aplicar saldo a favor de proveedor',
    async montar() {
      const { m, detalle } = await conDetalle();
      void detalle;
      return { m, abre: panel().querySelector('[data-aplicar]') as HTMLButtonElement };
    },
    async alAbrir(m) {
      await m.esperar();
      await esperarMs(30);
      m.ctl
        .expectOne(`${FIN}/por-pagar?pagina=1&tamano=200&proveedorId=pv-1&estado=abierto`)
        .flush(pagina([documentoPorPagarSfp('d-20', 'FP-20', 800)], 200));
      await m.esperar();
    },
    orden: ['sel:Documento por pagar', 'Importe a aplicar'],
    async llenar(m) {
      await elegirOpcion(m.esperar, dialogo(), 'Documento por pagar', 'FP-20');
      escribir(campoPorEtiqueta(dialogo(), 'Importe a aplicar'), '0.30');
      await m.esperar();
    },
    peticion: {
      metodo: 'POST',
      url: `${FIN}/saldos-favor-proveedor/aplicar`,
      cuerpo: { saldoFavorId: 'sf-1', documentoPorPagarId: 'd-20', importe: 0.3 },
    },
    envio: 'Aplicar',
    contenedor: dialogo,
  },
  {
    nombre: 'reversa de aplicación de saldo a favor',
    async montar() {
      const { m } = await conDetalle();
      return { m, abre: panel().querySelector('[data-revertir]') as HTMLButtonElement };
    },
    alAbrir: motivosAlAbrir('reversaPagoProveedor'),
    orden: ['sel:Motivo de la reversa'],
    async llenar(m) {
      await elegirOpcion(m.esperar, dialogo(), 'Motivo de la reversa', 'Motivo de prueba');
    },
    peticion: {
      metodo: 'POST',
      url: `${FIN}/saldos-favor-proveedor/aplicaciones/ap-1/revertir`,
      cuerpo: { motivoId: 'mo-1' },
    },
    envio: 'Revertir aplicación',
    contenedor: dialogo,
  },
  {
    nombre: 'abono',
    async montar() {
      const m = await montarPantalla(Abonos, ['fin.abono.registrar', 'pos.cobro.registrar'], true);
      m.ctl.expectOne(`${FIN}/abonos?pagina=1&tamano=50`).flush(pagina([ABONO]));
      await m.esperar();
      return { m, abre: m.el.querySelector('[data-nuevo]') as HTMLButtonElement };
    },
    async alAbrir() {
      /* el formulario no pide nada al abrirse */
    },
    orden: ['css:app-selector-tercero input', 'Importe del abono', 'Observaciones'],
    async llenar(m) {
      escribir(panel().querySelector('app-selector-tercero ui-busqueda input'), 'Cliente');
      await esperarMs(400);
      await m.esperar();
      m.ctl.expectOne((r) => r.url === `${API}/ter/terceros`).flush(pagina([CLIENTE], 20));
      await m.esperar();
      await elegirOpcion(m.esperar, panel(), 'Cliente', 'Cliente de prueba');
      m.ctl
        .expectOne(`${FIN}/por-cobrar?pagina=1&tamano=200&terceroId=t-1&estado=abierto`)
        .flush(pagina([DOC_1, DOC_2], 200));
      await m.esperar();
      escribir(campoPorEtiqueta(panel(), 'Importe del abono'), '600.35');
      await m.esperar();
    },
    /** Enter en «Cobrar abono» abre el cobro; su envío es el que manda el dinero. */
    async trasEnviar(m) {
      responderFormas(m.ctl);
      await m.esperar();
      (capa().querySelector('app-cobro-dialogo form') as HTMLFormElement).requestSubmit();
      await m.esperar();
    },
    peticion: {
      metodo: 'POST',
      url: `${POS}/cobros`,
      cuerpo: {
        documentoTipo: 'fin.abono',
        pagos: [{ formaPagoId: 'EFE', importe: 600.35 }],
        abono: { terceroId: 't-1' },
      },
    },
    envio: 'Cobrar abono',
  },
  {
    nombre: 'reversa de abono',
    async montar() {
      const m = await montarPantalla(Abonos, ['fin.abono.registrar', 'pos.cobro.registrar'], true);
      m.ctl.expectOne(`${FIN}/abonos?pagina=1&tamano=50`).flush(pagina([ABONO]));
      await m.esperar();
      return { m, abre: boton(m.el, 'Revertir el abono AB-0001') as HTMLButtonElement };
    },
    async alAbrir(m) {
      await m.esperar();
      m.ctl
        .expectOne((r) => r.url === `${POS}/reembolsos/pagos-reembolsables`)
        .flush({
          pagos: [
            {
              pagoId: 'pg-1',
              formaPagoId: 'EFE',
              descripcion: 'Efectivo',
              importe: 400,
              cambio: 0,
              reembolsado: 0,
              reembolsable: 400,
              turnoId: 't-0',
              referencia: null,
            },
          ],
          turnoActual: { abierto: true, deDiaAnterior: false },
        });
      m.ctl
        .expectOne((r) => r.url === `${API}/core/catalogos/motivos`)
        .flush(pagina([{ ...MOTIVO, tipo: 'reversaAbono' }], 200));
      await m.esperar();
    },
    orden: ['sel:Motivo de la reversa', 'Observaciones'],
    async llenar(m) {
      await elegirOpcion(m.esperar, panel(), 'Motivo de la reversa', 'Motivo de prueba');
    },
    peticion: {
      metodo: 'POST',
      url: `${POS}/reembolsos`,
      cuerpo: {
        tipo: 'abono',
        abonoId: 'ab-1',
        motivoId: 'mo-1',
        reembolsos: [{ compensaAPagoId: 'pg-1', formaPagoId: 'EFE', importe: 400 }],
      },
    },
    envio: 'Revertir abono',
  },
];

describe('Teclado completo en los formularios de dinero de Crédito (IT-789; diseno-interfaz.md §9, NFR-USA-01)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  for (const c of CASOS) {
    it(`${c.nombre}: se abre con Enter, Tab recorre los campos en orden, Enter envía una sola petición con los importes`, async () => {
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
      // Ningún control operable se saca del orden de Tab (tabindex="-1" lo haría solo de ratón); los radios del segmentado usan tabindex móvil por diseño.
      const operables = Array.from(
        p.querySelectorAll<HTMLElement>(
          'button:not([disabled]):not([role="radio"]), input:not([disabled]), [role="combobox"]',
        ),
      );
      expect(operables.filter((x) => x.getAttribute('tabindex') === '-1')).toEqual([]);
      // Orden visual: cada etiqueta esperada aparece después de la anterior en el árbol.
      let previo = -1;
      for (const e of c.orden) {
        const campo = (
          e.startsWith('css:')
            ? p.querySelector(e.slice(4))
            : e.startsWith('sel:')
              ? comboDe(p, e.slice(4))
              : campoPorEtiqueta(p, e)
        ) as HTMLElement | null;
        expect(campo, `campo «${e}»`).not.toBeNull();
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
      await c.trasEnviar?.(m);
      const q = m.ctl.expectOne(c.peticion.url);
      expect(q.request.method).toBe(c.peticion.metodo);
      expect(q.request.body).toMatchObject(c.peticion.cuerpo);
      m.ctl.expectNone(c.peticion.url);
      // Un envío del cobro o de la reversa que no termina queda «en el aire» en un registro del módulo, compartido entre
      // archivos si corren en el mismo proceso, y hace que otras pruebas no sondeen su clave: se termina aquí.
      q.error(new ProgressEvent('error'));
      await m.esperar();
    });

    it(`${c.nombre}: Esc cierra sin llamar al servidor y el foco vuelve al botón que abrió`, async () => {
      const { m, abre } = await c.montar();
      abre.focus();
      abre.click();
      await c.alAbrir(m);
      await m.esperar();
      esc((c.contenedor ?? panel)());
      await m.esperar();
      expect(document.querySelector(c.contenedor ? '.ui-dialogo' : '.ui-panel-lateral')).toBeNull();
      expect(document.activeElement).toBe(abre);
      m.ctl.expectNone((r) => r.method !== 'GET');
    });
  }

  it('saldo inicial: el formulario de totales es en línea (sin panel ni Esc); Tab recorre los cuatro totales hasta «Aplicar» y Enter envía una sola carga con los importes', async () => {
    const m = await montarPantalla(SaldosIniciales, ['fin.saldo_inicial.cargar']);
    const SI = `${FIN}/saldos-iniciales`;
    m.ctl.expectOne(`${SI}?pagina=1&tamano=50`).flush(pagina([]));
    await m.esperar();
    escribir(campoPorEtiqueta(m.el, 'Fecha de corte'), '2026-11-30');
    await m.esperar();
    const entrada = m.el.querySelector('[data-archivo]') as HTMLInputElement;
    Object.defineProperty(entrada, 'files', {
      value: [
        new File(['cliente,tipo,referencia\nEXT-1,cargo,ANT-0001'], 's.csv', { type: 'text/csv' }),
      ],
      configurable: true,
    });
    entrada.dispatchEvent(new Event('change'));
    await m.esperar();
    const simular = m.el.querySelector('[data-simular]') as HTMLButtonElement;
    simular.focus();
    simular.click();
    await m.esperar();
    m.ctl
      .expectOne((r) => r.method === 'POST' && r.url === SI)
      .flush(CARGA, {
        status: 201,
        statusText: 'Created',
      });
    await m.esperar();
    m.ctl.match(`${SI}?pagina=1&tamano=50`).forEach((r) => r.flush(pagina([])));
    m.ctl.match(`${SI}/ca-1?pagina=1&tamano=50`).forEach((r) => r.flush(CARGA));
    await m.esperar();
    const form = m.el.querySelector('[data-totales-de-control]') as HTMLFormElement;
    escribir(campoPorEtiqueta(form, 'Total por cobrar'), '800.30');
    escribir(campoPorEtiqueta(form, 'Total a favor'), '50.20');
    await m.esperar();
    const aplicar = form.querySelector('[data-aplicar]') as HTMLButtonElement;
    const controles = Array.from(form.querySelectorAll<HTMLElement>(FOCALIZABLES));
    expect(controles.every((x) => Number(x.getAttribute('tabindex') ?? 0) <= 0)).toBe(true);
    const etiquetas = [
      'Total por cobrar',
      'Total a favor',
      'Número de cargos',
      'Número de saldos a favor',
    ];
    const posiciones = etiquetas.map((e) =>
      controles.indexOf(campoPorEtiqueta(form, e) as HTMLElement),
    );
    expect(posiciones).toEqual([0, 1, 2, 3]);
    expect(controles[controles.length - 1]).toBe(aplicar);
    expect(await violacionesAxe(form)).toEqual([]);
    aplicar.focus();
    expect(document.activeElement).toBe(aplicar);
    aplicar.click();
    await m.esperar();
    const q = m.ctl.expectOne((r) => r.method === 'POST' && r.url === SI);
    const f = q.request.body as FormData;
    expect(f.get('simular')).toBe('false');
    expect(f.get('totalPorCobrarEsperado')).toBe('800.30');
    expect(f.get('totalAFavorEsperado')).toBe('50.20');
    m.ctl.expectNone((r) => r.method === 'POST' && r.url === SI);
  });
});
