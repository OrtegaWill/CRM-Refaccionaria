import type { TestRequest } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap } from '@angular/router';
import { esUuidV7 } from '@nucleo/comun/identificadores';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  capa,
  componenteDe,
  conSesion,
  escribir,
  limpiar,
  simularMedidasDeTabla,
  campoPorEtiqueta,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import {
  MOTIVOS_URL,
  PERMISOS_DE_VENTA,
  POS,
  TURNO_ABIERTO,
  VEN,
  calculoDePrueba,
  configurarVen,
  responderCalculos,
} from '../../pruebas/ven';
import { CarritoDeVenta } from './carrito';
import { Cotizaciones } from './cotizaciones';
import { Pendientes } from './pendientes';
import { VentaMostrador } from './venta-mostrador';

const COT_URL = `${VEN}/cotizaciones`;
const COTIZAR = ['ven.cotizacion.crear'];

const LINEA = {
  id: 'cl-l1',
  conceptoId: 'c-1',
  tipo: 'producto',
  codigo: 'COD-001',
  descripcion: 'Concepto de prueba uno',
  unidad: { clave: 'PZA', nombre: 'Pieza' },
  cantidad: 2,
  cantidadConvertida: 0,
  pendiente: 2,
  precioLista: 70,
  descuento: { tipo: 'ninguno', porcentaje: 0, monto: 0 },
  precioAplicado: 70,
  base: 140,
  impuestos: [],
  importe: 140,
};
const COT = {
  id: 'cot-1',
  folio: 'C-000001',
  estado: 'abierta',
  cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
  vigenteHasta: '2999-12-31',
  moneda: 'MXN',
  preciosConImpuesto: false,
  subtotal: 140,
  descuentoTotal: 0,
  impuestos: 22.4,
  total: 162.4,
  lineas: [LINEA],
  conversiones: [],
  perdida: null,
  creadaPor: { id: 'u-1', nombre: 'Vendedora de prueba' },
  creadaEn: '2026-12-01T09:30:00-06:00',
  version: 3,
};
const ELEMENTO = {
  id: 'cot-1',
  folio: 'C-000001',
  estado: 'abierta',
  cliente: COT.cliente,
  total: 162.4,
  vigenteHasta: '2999-12-31',
  creadaPor: COT.creadaPor,
  creadaEn: COT.creadaEn,
};
/** Lo que responde la preparación sin efecto de convertir: el servidor calcula con los precios firmes. */
const PREP = {
  cotizacionId: 'cot-1',
  folio: 'C-000001',
  vigenteHasta: '2999-12-31',
  venta: {
    clienteId: 'cl-1',
    cotizacionId: 'cot-1',
    lineas: [{ conceptoId: 'c-1', cantidad: 2, cotizacionLineaId: 'cl-l1' }],
  },
  calculo: calculoDePrueba([{ lineaId: 'x', conceptoId: 'c-1', cantidad: 2 }]),
};
const flush = (q: TestRequest, c: number, cuerpo: object) =>
  q.flush(cuerpo, { status: c, statusText: 'x' });

async function montarMostrador(
  consulta: Record<string, string>,
  p = [...PERMISOS_DE_VENTA, ...COTIZAR],
) {
  const ctl = configurarVen();
  // La dirección con la que llega la persona (`/venta?cotizacion=…`): se fija en la ruta activa.
  Object.defineProperty(TestBed.inject(ActivatedRoute).snapshot, 'queryParamMap', {
    value: convertToParamMap(consulta),
    configurable: true,
  });
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(VentaMostrador);
  f.detectChanges();
  ctl.expectOne(`${POS}/turnos/actual`).flush(TURNO_ABIERTO);
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
type M = Awaited<ReturnType<typeof montarMostrador>>;

const URL_CONTEXTO = '/core/sesiones/contexto';
/** El contexto de sesión con la zona de la sucursal; sin zona, como un servidor que no la manda. */
async function responderZona(m: M, zonaHoraria: string | null = 'America/Mexico_City') {
  m.ctl
    .expectOne((r) => r.url.endsWith(URL_CONTEXTO))
    .flush({
      empresa: { id: 'e-1', nombre: 'Empresa de ejemplo' },
      sucursal: { id: 's-1', codigo: 'CEN', nombre: 'Centro', ...(zonaHoraria && { zonaHoraria }) },
    });
  await asentar(m.f);
}

/** Responde lo que el mostrador pide al convertir: la cotización, la preparación y los precios de hoy. */
async function prepararConversionDe(m: M, cot: object, prep: object | null, hoy?: object) {
  await responderZona(m);
  m.ctl.expectOne(`${COT_URL}/cot-1`).flush(cot);
  await asentar(m.f);
  if (prep === null) return;
  m.ctl.expectOne(`${COT_URL}/cot-1/convertir`).flush(prep);
  await asentar(m.f);
  m.ctl
    .expectOne(`${VEN}/precios/calcular`)
    .flush(hoy ?? calculoDePrueba([{ lineaId: 'cl-l1', conceptoId: 'c-1', cantidad: 2 }]));
  await asentar(m.f);
}

describe('Cotizaciones en el mostrador (IT-042; SPEC-VEN-002 §5.1, criterios 5 y 6)', () => {
  afterEach(() => {
    limpiar();
    localStorage.clear();
  });

  it('AC-VEN-06: convertir una vigente avisa, y el precio del ticket es el que calcula el servidor, no el de la cotización', async () => {
    const m = await montarMostrador({ cotizacion: 'cot-1' });
    await prepararConversionDe(m, COT, PREP);
    expect(capa().querySelector('[data-sin-novedad]')).not.toBeNull();
    (capa().querySelector('[data-convertir]') as HTMLButtonElement).click();
    await asentar(m.f);
    // El ticket pide el cálculo con el origen; nada del importe de la cotización viaja ni se muestra.
    const q = m.ctl.expectOne(`${VEN}/precios/calcular`);
    expect(q.request.body).toEqual({
      clienteId: 'cl-1',
      cotizacionId: 'cot-1',
      lineas: [
        { lineaId: expect.any(String), conceptoId: 'c-1', cantidad: 2, cotizacionLineaId: 'cl-l1' },
      ],
      incluirExistencia: true,
    });
    expect(esUuidV7(q.request.body.lineas[0].lineaId)).toBe(true);
    q.flush(calculoDePrueba(q.request.body.lineas));
    await asentar(m.f);
    // 2 × 100 de lista del servidor simulado + 16 % = 232.00; la cotización decía 162.40.
    expect(m.el.querySelector('[data-total-venta]')?.textContent).toContain('$232.00');
    expect(m.el.textContent).not.toContain('162.40');
    expect(m.el.querySelector('[data-origen-cotizacion]')?.textContent).toContain('C-000001');
    expect(m.el.querySelector('[data-ajuste]')).toBeNull();
  });

  it('criterio 5: una cotización vencida lo dice ANTES y no se convierte sin que la persona decida', async () => {
    const m = await montarMostrador({ cotizacion: 'cot-1' });
    await prepararConversionDe(m, { ...COT, estado: 'vencida' }, null);
    expect(capa().querySelector('[data-vencida]')?.textContent).toContain('venció');
    m.ctl.expectNone(`${COT_URL}/cot-1/convertir`);
    expect(capa().querySelector('[data-convertir]')).toBeNull();
    expect(m.el.querySelectorAll('[data-linea]')).toHaveLength(0);
  });

  it('criterio 5: abierta con la fecha pasada también es vencida, aunque la tarea no la haya marcado', async () => {
    const m = await montarMostrador({ cotizacion: 'cot-1' });
    await prepararConversionDe(m, { ...COT, vigenteHasta: '2020-01-31' }, null);
    expect(capa().querySelector('[data-vencida]')).not.toBeNull();
    m.ctl.expectNone(`${COT_URL}/cot-1/convertir`);
  });

  // A las 10:30 UTC del 10 de marzo el aparato está en el 10; Kiritimati ya en el 11 y Pago Pago todavía en el 9.
  describe('BR-CORE-007: la vigencia se mide con el hoy de la sucursal, no con el del aparato (IT-565)', () => {
    beforeEach(() => {
      vi.useFakeTimers({ toFake: ['Date'] });
      vi.setSystemTime(new Date('2026-03-10T10:30:00Z'));
    });
    afterEach(() => vi.useRealTimers());

    async function convertir(vigenteHasta: string, zona: string | null) {
      const m = await montarMostrador({ cotizacion: 'cot-1' });
      await responderZona(m, zona);
      m.ctl.expectOne(`${COT_URL}/cot-1`).flush({ ...COT, vigenteHasta });
      await asentar(m.f);
      return m;
    }

    it('con el aparato atrasado, la que la sucursal ya venció se dice vencida', async () => {
      const m = await convertir('2026-03-10', 'Pacific/Kiritimati');
      expect(capa().querySelector('[data-vencida]')).not.toBeNull();
      m.ctl.expectNone(`${COT_URL}/cot-1/convertir`);
    });

    it('con el aparato adelantado, la vigente en la sucursal se pregunta al servidor', async () => {
      const m = await convertir('2026-03-09', 'Pacific/Pago_Pago');
      expect(document.querySelector('[data-vencida]')).toBeNull();
      m.ctl.expectOne(`${COT_URL}/cot-1/convertir`);
    });

    it('sin zona, no se da por vencida con la fecha del aparato', async () => {
      const m = await convertir('2026-03-09', null);
      m.ctl.expectOne(`${COT_URL}/cot-1/convertir`);
    });
  });

  it('criterio 5: el servidor dice vencida al convertir y la pantalla ofrece los precios de hoy', async () => {
    const m = await montarMostrador({ cotizacion: 'cot-1' });
    await responderZona(m);
    m.ctl.expectOne(`${COT_URL}/cot-1`).flush(COT);
    await asentar(m.f);
    flush(m.ctl.expectOne(`${COT_URL}/cot-1/convertir`), 422, { codigo: 'ven.cotizacion.vencida' });
    await asentar(m.f);
    expect(capa().querySelector('[data-vencida]')).not.toBeNull();
    (capa().querySelector('[data-precios-de-hoy]') as HTMLButtonElement).click();
    await asentar(m.f);
    // Como venta nueva: sin cotización de origen en el cálculo.
    const q = m.ctl.expectOne(`${VEN}/precios/calcular`);
    expect(q.request.body.cotizacionId).toBeUndefined();
    expect(q.request.body.lineas[0].cotizacionLineaId).toBeUndefined();
  });

  it('criterio 5: precios cambiados y faltantes se dicen antes de convertir', async () => {
    const m = await montarMostrador({ cotizacion: 'cot-1' });
    const hoy = calculoDePrueba([
      { lineaId: 'cl-l1', conceptoId: 'c-1', cantidad: 2, precioManual: 120 },
    ]);
    const prepConFalta = {
      ...PREP,
      calculo: {
        ...PREP.calculo,
        lineas: PREP.calculo.lineas.map((l) => ({ ...l, faltante: { cantidad: 1 } })),
      },
    };
    await prepararConversionDe(m, COT, prepConFalta, hoy);
    expect(capa().querySelector('[data-precios-cambiados]')?.textContent).toContain('COD-001');
    expect(capa().querySelector('[data-faltantes]')?.textContent).toContain('faltan 1');
    expect(capa().querySelector('[data-sin-novedad]')).toBeNull();
    // Cancelar no carga nada.
    (capa().querySelector('[data-no-convertir]') as HTMLButtonElement).click();
    await asentar(m.f);
    expect(m.el.querySelectorAll('[data-linea]')).toHaveLength(0);
    m.ctl.expectNone(`${VEN}/precios/calcular`);
  });

  it('criterio 7: el aviso pasa axe', async () => {
    const m = await montarMostrador({ cotizacion: 'cot-1' });
    await prepararConversionDe(m, { ...COT, estado: 'vencida' }, null);
    expect(await violacionesAxe(capa())).toEqual([]);
  });

  async function conTicketYCliente() {
    const m = await montarMostrador({});
    const carrito = (m.f.componentInstance as unknown as { carrito: CarritoDeVenta }).carrito;
    carrito.agregar({ conceptoId: 'c-1', codigo: 'COD-001', nombre: 'Concepto de prueba uno' });
    await asentar(m.f);
    responderCalculos(m.ctl);
    await asentar(m.f);
    return { m, carrito };
  }

  it('guarda la cotización: cuerpo exacto, con total del servidor y clave de idempotencia', async () => {
    const { m, carrito } = await conTicketYCliente();
    carrito.fijarCliente({ id: 'cl-1', nombre: 'Cliente de prueba' });
    await asentar(m.f);
    responderCalculos(m.ctl);
    await asentar(m.f);
    (m.el.querySelector('[data-guardar-cotizacion]') as HTMLButtonElement).click();
    await asentar(m.f);
    const q = m.ctl.expectOne(COT_URL);
    expect(q.request.method).toBe('POST');
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    expect(q.request.body).toEqual({
      cotizacionId: expect.any(String),
      clienteId: 'cl-1',
      lineas: [{ lineaId: expect.any(String), conceptoId: 'c-1', cantidad: 1 }],
      totalEsperado: 116,
    });
    flush(q, 201, { ...COT, id: 'cot-9', folio: 'C-000009' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-cotizacion-guardada]')?.textContent).toContain('C-000009');
    expect(m.el.querySelectorAll('[data-linea]')).toHaveLength(0);
  });

  it('al público en general no se cotiza: lo dice y no envía nada', async () => {
    const { m } = await conTicketYCliente();
    (m.el.querySelector('[data-guardar-cotizacion]') as HTMLButtonElement).click();
    await asentar(m.f);
    m.ctl.expectNone(COT_URL);
    expect(m.el.querySelector('[data-error-accion]')?.textContent).toContain('público en general');
  });

  it('criterio 6: sin vigencia configurada lo dice y no inventa una', async () => {
    const { m, carrito } = await conTicketYCliente();
    carrito.fijarCliente({ id: 'cl-1', nombre: 'Cliente de prueba' });
    await asentar(m.f);
    responderCalculos(m.ctl);
    await asentar(m.f);
    (m.el.querySelector('[data-guardar-cotizacion]') as HTMLButtonElement).click();
    await asentar(m.f);
    flush(m.ctl.expectOne(COT_URL), 422, { codigo: 'ven.cotizacion.vigencia_no_configurada' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-accion]')?.textContent).toContain(
      'No hay días de vigencia configurados',
    );
    // El ticket se conserva para guardar cuando se configure.
    expect(m.el.querySelectorAll('[data-linea]')).toHaveLength(1);
  });

  it('editar: carga la cotización abierta y guarda con su versión, sin mandar el cliente si no cambió', async () => {
    const m = await montarMostrador({ editarCotizacion: 'cot-1' });
    m.ctl.expectOne(`${COT_URL}/cot-1`).flush(COT);
    await asentar(m.f);
    responderCalculos(m.ctl);
    await asentar(m.f);
    (m.el.querySelector('[data-guardar-cotizacion]') as HTMLButtonElement).click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${COT_URL}/cot-1`);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({
      lineas: [{ lineaId: expect.any(String), conceptoId: 'c-1', cantidad: 2 }],
      totalEsperado: 232,
      version: 3,
    });
    // Corregir no es vender: no se puede cobrar desde aquí.
    expect((m.el.querySelector('[data-cobrar]') as HTMLButtonElement).disabled).toBe(true);
  });

  it('una cotización con ventas hechas no se edita', async () => {
    const m = await montarMostrador({ editarCotizacion: 'cot-1' });
    m.ctl
      .expectOne(`${COT_URL}/cot-1`)
      .flush({ ...COT, conversiones: [{ documentoId: 'd', folio: 'A-1', convertidaEn: 'x' }] });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-accion]')?.textContent).toContain('ya tiene ventas');
    expect(m.el.querySelectorAll('[data-linea]')).toHaveLength(0);
  });
});

describe('Lista y detalle de cotizaciones (IT-042; SPEC-VEN-002 §5.1)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
    localStorage.clear();
  });

  async function montar(p: string[], conMotivos: object[] | null = null) {
    const ctl = configurarVen();
    await conSesion(ctl, permisos(...p));
    const f = TestBed.createComponent(Cotizaciones);
    f.detectChanges();
    if (p.length > 0) ctl.expectOne(`${COT_URL}?pagina=1&tamano=50`).flush(pagina([ELEMENTO]));
    await asentar(f);
    return { f, ctl, el: f.nativeElement as HTMLElement, conMotivos };
  }

  it('lista con folio, cliente, estado y vigencia; axe sin violaciones', async () => {
    const m = await montar(COTIZAR);
    const t = m.el.textContent ?? '';
    expect(t).toContain('C-000001');
    expect(t).toContain('2999-12-31');
    expect(t).toContain('Abierta');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('quien no tiene consultar_todas solo ve las suyas: no manda creadaPor y lo dice', async () => {
    const m = await montar(COTIZAR);
    expect(m.el.querySelector('[data-solo-las-suyas]')).not.toBeNull();
    expect(m.el.querySelector('[data-solo-mias]')).toBeNull();
  });

  it('con consultar_todas puede limitarse a las suyas, con el filtro creadaPor', async () => {
    const m = await montar([...COTIZAR, 'ven.cotizacion.consultar_todas']);
    expect(m.el.querySelector('[data-solo-las-suyas]')).toBeNull();
    const casilla = m.el.querySelector('[data-solo-mias]') as HTMLInputElement;
    casilla.checked = true;
    casilla.dispatchEvent(new Event('change'));
    await asentar(m.f);
    const q = m.ctl.expectOne((r) => r.url === COT_URL && r.params.has('creadaPor'));
    expect(q.request.params.get('creadaPor')).toBeTruthy();
    q.flush(pagina([]));
  });

  it('pedido de Will: después de elegir un estado se puede volver a «Todas»', async () => {
    const m = await montar(COTIZAR);
    const combo = () =>
      [...m.el.querySelectorAll('ui-selector')]
        .find((x) => x.textContent?.includes('Estado'))!
        .querySelector('[role=combobox]') as HTMLElement;
    const elegir = async (texto: string) => {
      combo().click();
      await asentar(m.f);
      [...document.querySelectorAll<HTMLElement>('.ui-selector-opcion')]
        .find((o) => o.textContent?.trim() === texto)!
        .click();
      await asentar(m.f);
    };
    await elegir('Vencidas');
    m.ctl
      .expectOne((r) => r.url === COT_URL && r.params.get('estado') === 'vencida')
      .flush(pagina([]));
    await elegir('Todas');
    const q = m.ctl.expectOne((r) => r.url === COT_URL && r.params.get('tamano') === '50');
    expect(q.request.params.has('estado')).toBe(false);
    q.flush(pagina([]));
    expect(combo().textContent?.trim()).toBe('Todas');
  });

  it('pedido de Will: el cliente es un solo combo; al escribir busca en el servidor y filtra por el elegido', async () => {
    const m = await montar(COTIZAR);
    expect(m.el.querySelectorAll('app-selector-tercero input').length).toBe(1);
    for (const r of m.ctl.match((r) => r.url.endsWith('/ter/terceros'))) r.flush(pagina([]));
    const entrada = m.el.querySelector('app-selector-tercero input') as HTMLInputElement;
    entrada.focus();
    entrada.value = 'sabi';
    entrada.dispatchEvent(new Event('input'));
    await new Promise((ok) => setTimeout(ok, 300));
    await asentar(m.f);
    const busqueda = m.ctl.expectOne((r) => r.url.endsWith('/ter/terceros'));
    expect(busqueda.request.params.get('q')).toBe('sabi');
    expect(busqueda.request.params.get('rol')).toBe('cliente');
    busqueda.flush(pagina([{ id: 'ter-9', nombre: 'Taller de prueba Sabino', activo: true }]));
    await asentar(m.f);
    const opciones = [...document.querySelectorAll<HTMLElement>('.ui-selector-opcion')];
    expect(opciones.map((o) => o.textContent?.trim())).toEqual(['Taller de prueba Sabino']);
    opciones[0].click();
    await asentar(m.f);
    const q = m.ctl.expectOne((r) => r.url === COT_URL && r.params.has('clienteId'));
    expect(q.request.params.get('clienteId')).toBe('ter-9');
    q.flush(pagina([]));
    m.ctl.match(() => true);
  });

  it('sin permiso lo dice y no pide nada', async () => {
    const m = await montar([]);
    expect(m.el.textContent).toContain('No tienes permiso para consultar cotizaciones');
    m.ctl.expectNone((r) => r.url.startsWith(COT_URL));
  });

  async function abrirDetalle(m: Awaited<ReturnType<typeof montar>>, cot: object = COT) {
    boton(m.el, 'Ver cotización C-000001')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${COT_URL}/cot-1`).flush(cot);
    await asentar(m.f);
  }

  it('el detalle ofrece PDF, editar, convertir y perder según estado y permisos', async () => {
    const m = await montar([...COTIZAR, 'ven.venta.crear']);
    await abrirDetalle(m);
    const p = capa();
    expect(p.textContent).toContain('Vigente hasta 2999-12-31');
    for (const a of ['pdf', 'editar', 'convertir', 'perder'])
      expect(p.querySelector(`[data-${a}]`)).not.toBeNull();
  });

  it('IT-640 (SPEC-CAT-002 AC-V2-03): el detalle marca en texto la línea con precio de sucursal y no las demás', async () => {
    const m = await montar([...COTIZAR, 'ven.venta.crear']);
    await abrirDetalle(m, {
      ...COT,
      lineas: [
        { ...LINEA, origenPrecio: 'sucursal' },
        { ...LINEA, id: 'cl-l2', codigo: 'COD-002', origenPrecio: 'empresa' },
      ],
    });
    const marcas = capa().querySelectorAll('[data-origen-precio]');
    expect(marcas.length).toBe(1);
    expect(marcas[0].textContent?.trim()).toBe('Precio de sucursal');
  });

  it('IT-640: sin origen de precio en la cotización no sale ninguna marca', async () => {
    const m = await montar([...COTIZAR, 'ven.venta.crear']);
    await abrirDetalle(m);
    expect(capa().querySelector('[data-origen-precio]')).toBeNull();
  });

  it('una convertida solo se consulta y sin ver ventas no se ofrece convertir', async () => {
    const m = await montar(COTIZAR);
    await abrirDetalle(m, { ...COT, estado: 'convertida' });
    expect(capa().querySelector('[data-editar]')).toBeNull();
    expect(capa().querySelector('[data-perder]')).toBeNull();
    expect(capa().querySelector('[data-convertir]')).toBeNull();
  });

  it('criterio 6: sin motivos de pérdida lo dice y no deja marcarla', async () => {
    const m = await montar(COTIZAR);
    await abrirDetalle(m);
    (capa().querySelector('[data-perder]') as HTMLButtonElement).click();
    await asentar(m.f);
    m.ctl.expectOne((r) => r.url === MOTIVOS_URL).flush(pagina([], 200));
    await asentar(m.f);
    expect(capa().querySelector('[data-sin-motivos]')).not.toBeNull();
    expect((capa().querySelector('[data-confirmar-perdida]') as HTMLButtonElement).disabled).toBe(
      true,
    );
  });

  it('marcar perdida: POST con motivo del catálogo y versión', async () => {
    const m = await montar(COTIZAR);
    await abrirDetalle(m);
    (capa().querySelector('[data-perder]') as HTMLButtonElement).click();
    await asentar(m.f);
    const mot = m.ctl.expectOne((r) => r.url === MOTIVOS_URL);
    expect(mot.request.params.get('tipo')).toBe('perdidaCotizacion');
    mot.flush(
      pagina(
        [
          {
            id: 'mo-1',
            clave: 'M1',
            descripcion: 'Motivo de prueba',
            tipo: 'perdidaCotizacion',
            activo: true,
          },
        ],
        200,
      ),
    );
    await asentar(m.f);
    const componente = componenteDe<{ motivoId: { set: (v: string) => void } }>(
      capa().querySelector('app-cotizacion-detalle') as Element,
    );
    componente.motivoId.set('mo-1');
    (capa().querySelector('[data-confirmar-perdida]') as HTMLButtonElement).click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${COT_URL}/cot-1/perder`);
    expect(q.request.body).toEqual({ motivoId: 'mo-1', version: 3 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({
      ...COT,
      estado: 'perdida',
      perdida: { motivo: { id: 'mo-1', descripcion: 'Motivo de prueba' } },
    });
    await asentar(m.f);
    expect(capa().querySelector('[data-perdida]')?.textContent).toContain('Motivo de prueba');
  });
});

describe('Saldo a favor al cobrar (IT-042; SPEC-VEN-003 §5.1, SPEC-FIN-001 §5.1)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
    localStorage.clear();
  });
  const PEND = {
    documentoTipo: 'ven.documento',
    documentoId: 'doc-1',
    folio: 'A-000777',
    cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
    vendedor: { id: 'u-2', nombre: 'Vendedor de prueba' },
    total: 500,
    saldoPorPagar: 500,
    creadoEn: '2026-12-02T09:30:00-06:00',
  };
  const DOC = {
    id: 'doc-1',
    folio: 'A-000777',
    estado: 'confirmado',
    moneda: 'MXN',
    saldoPorPagar: 500,
    version: 4,
    lineas: [],
    cliente: PEND.cliente,
  };
  const APLICAR = `${VEN}/documentos/doc-1/aplicar-saldo-favor`;

  async function abrir(disponible = 120) {
    const ctl = configurarVen();
    await conSesion(ctl, permisos('pos.cobro.registrar', 'ven.venta.crear', 'fin.abono.registrar'));
    const f = TestBed.createComponent(Pendientes);
    f.detectChanges();
    ctl.expectOne(`${POS}/pendientes-cobro?pagina=1&tamano=50`).flush(pagina([PEND]));
    await asentar(f);
    boton(f.nativeElement, 'Aplicar saldo a favor a A-000777')?.click();
    await asentar(f);
    ctl.expectOne(`${VEN}/documentos/doc-1`).flush(DOC);
    ctl
      .expectOne((r) => r.url.endsWith('/fin/saldos-favor'))
      .flush({ datos: [], pagina: 1, tamano: 1, total: 1, saldoTotal: disponible });
    await asentar(f);
    return { f, ctl };
  }
  const escribirImporte = async (m: Awaited<ReturnType<typeof abrir>>, v: string) => {
    escribir(campoPorEtiqueta(capa(), 'Importe a aplicar'), v);
    await asentar(m.f);
  };
  const aplicar = async (m: Awaited<ReturnType<typeof abrir>>) => {
    (capa().querySelector('[data-aplicar]') as HTMLButtonElement).click();
    await asentar(m.f);
  };

  it('muestra lo disponible que dice el servidor y lo que falta por cobrar', async () => {
    const m = await abrir();
    expect(capa().querySelector('[data-disponible]')?.textContent).toContain('$120.00');
    expect(capa().querySelector('[data-por-cobrar]')?.textContent).toContain('$500.00');
    expect(await violacionesAxe(capa())).toEqual([]);
    expect(m.f).toBeTruthy();
  });

  it('nunca aplica más del disponible ni más de lo que falta: no envía', async () => {
    const m = await abrir(120);
    await escribirImporte(m, '120.01');
    expect((capa().querySelector('[data-aplicar]') as HTMLButtonElement).disabled).toBe(true);
    expect(capa().textContent).toContain('no tiene tanto saldo a favor');
    await escribirImporte(m, '1,5');
    expect((capa().querySelector('[data-aplicar]') as HTMLButtonElement).disabled).toBe(true);
    await aplicar(m);
    m.ctl.expectNone(APLICAR);
  });

  it('aplica: cuerpo exacto con versión y clave, y muestra lo que dice el servidor (sin cambio)', async () => {
    const m = await abrir(120);
    await escribirImporte(m, '80.50');
    await aplicar(m);
    const q = m.ctl.expectOne(APLICAR);
    expect(q.request.body).toEqual({ aplicacionId: expect.any(String), importe: 80.5, version: 4 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({
      documentoId: 'doc-1',
      folio: 'A-000777',
      aplicado: 80.5,
      saldoPorPagar: 419.5,
      saldoFavorRestante: 39.5,
      pagado: false,
      version: 5,
    });
    await asentar(m.f);
    const t = capa().querySelector('[data-aplicado]')?.textContent ?? '';
    expect(t).toContain('$80.50');
    expect(t).toContain('$419.50');
    expect(t).toContain('$39.50');
  });

  it('el servidor dice que no alcanza: se muestra lo disponible que él informa', async () => {
    const m = await abrir(500);
    await escribirImporte(m, '300');
    await aplicar(m);
    flush(m.ctl.expectOne(APLICAR), 422, {
      codigo: 'ven.saldo_favor.insuficiente',
      disponible: 40,
    });
    await asentar(m.f);
    expect(capa().querySelector('[data-error-saldo]')?.textContent).toContain(
      'no tiene tanto saldo',
    );
    expect(capa().querySelector('[data-disponible]')?.textContent).toContain('$40.00');
  });

  it('respuesta perdida: se repite el mismo envío (misma clave y mismo cuerpo), nunca otro', async () => {
    const m = await abrir(120);
    await escribirImporte(m, '50');
    await aplicar(m);
    const q1 = m.ctl.expectOne(APLICAR);
    const clave = q1.request.headers.get('Idempotency-Key');
    const cuerpo = q1.request.body;
    q1.error(new ProgressEvent('error'));
    await asentar(m.f);
    expect(capa().querySelector('[data-por-confirmar]')).not.toBeNull();
    // No se puede editar ni enviar otro mientras tanto.
    expect((capa().querySelector('[data-aplicar]') as HTMLButtonElement).disabled).toBe(true);
    (capa().querySelector('[data-reintentar]') as HTMLButtonElement).click();
    await asentar(m.f);
    const q2 = m.ctl.expectOne(APLICAR);
    expect(q2.request.headers.get('Idempotency-Key')).toBe(clave);
    expect(q2.request.body).toEqual(cuerpo);
    q2.flush({
      documentoId: 'doc-1',
      folio: 'A-000777',
      aplicado: 50,
      saldoPorPagar: 450,
      saldoFavorRestante: 70,
      pagado: false,
      version: 5,
    });
    await asentar(m.f);
    expect(capa().querySelector('[data-aplicado]')).not.toBeNull();
  });
});
