import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { elegirOpcion } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { ImpresionServicio } from '../ventas/impresion';
import { CLIENTE, DOC_1, DOC_2, DOC_SI, FIN, LINEA, SALDO_FAVOR_SI } from './datos-de-prueba';
import { EstadoDeCuenta, htmlDeEstadoDeCuenta } from './estado-cuenta';
import { PorCobrar } from './por-cobrar';
import { SaldosFavor } from './saldos-favor';

const esperarMs = (ms: number) => new Promise((r) => setTimeout(r, ms));

async function elegirCliente(
  f: { nativeElement: HTMLElement },
  ctl: ReturnType<typeof configurar>,
  asentarF: () => Promise<void>,
) {
  escribir(f.nativeElement.querySelector('app-selector-tercero ui-busqueda input'), 'Cliente');
  await esperarMs(400);
  await asentarF();
  ctl.expectOne((r) => r.url === `${API}/ter/terceros`).flush(pagina([CLIENTE], 20));
  await asentarF();
  await elegirOpcion(asentarF, f.nativeElement, 'Cliente', 'Cliente de prueba');
}

describe('Por cobrar (IT-038; SPEC-FIN-001 §5.1, FR-FIN-003)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function montar(p: string[]) {
    const ctl = configurar();
    await conSesion(ctl, permisos(...p));
    const f = TestBed.createComponent(PorCobrar);
    f.detectChanges();
    await asentar(f);
    return { f, ctl, el: f.nativeElement as HTMLElement, esperar: () => asentar(f) };
  }

  it('con fin.credito.administrar lista todo, lo más antiguo primero, con saldo y días vencidos del servidor', async () => {
    const m = await montar(['fin.credito.administrar']);
    m.ctl.expectOne(`${FIN}/por-cobrar?pagina=1&tamano=50`).flush(pagina([DOC_1, DOC_2]));
    await m.esperar();
    const t = m.el.textContent ?? '';
    expect(t).toContain('A-000101');
    expect(t).toContain('$500.00');
    expect(t).toContain('7 días');
    expect(t).toContain('Vencido');
    expect(t).toContain('A-000102');
  });

  it('solo con fin.abono.registrar el cliente es obligatorio: sin él no se consulta nada y lo dice (duda T7)', async () => {
    const m = await montar(['fin.abono.registrar']);
    expect(m.el.querySelector('[data-falta-filtro]')?.textContent).toContain(
      'Elige primero al cliente',
    );
    m.ctl.expectNone((r) => r.url.startsWith(`${FIN}/por-cobrar`));
    await elegirCliente(m.f, m.ctl, m.esperar);
    const q = m.ctl.expectOne((r) => r.url === `${FIN}/por-cobrar`);
    expect(q.request.params.get('terceroId')).toBe('t-1');
    q.flush(pagina([DOC_1]));
    await m.esperar();
    expect(m.el.textContent).toContain('A-000101');
  });

  it('sin ningún permiso de FIN lo dice; un error se dice como error', async () => {
    const a = await montar(['ven.venta.crear']);
    expect(a.el.textContent).toContain('No tienes permiso para ver lo que se debe');
    limpiar();
    TestBed.resetTestingModule();
    const b = await montar(['fin.credito.administrar']);
    b.ctl
      .expectOne(`${FIN}/por-cobrar?pagina=1&tamano=50`)
      .flush({}, { status: 500, statusText: 'x' });
    await b.esperar();
    expect(b.el.querySelector('[data-error]')).not.toBeNull();
  });

  it('marca «Saldo inicial» con la referencia anterior solo en lo que viene del sistema anterior (§14.4)', async () => {
    const m = await montar(['fin.credito.administrar']);
    m.ctl.expectOne(`${FIN}/por-cobrar?pagina=1&tamano=50`).flush(pagina([DOC_SI, DOC_2]));
    await m.esperar();
    const t = m.el.textContent ?? '';
    expect(t).toContain('Saldo inicial · ANT-0001');
    expect(t.match(/Saldo inicial/g)?.length).toBe(1);
  });

  it('IT-263, SPEC-FIN-001 §14.4: un saldo inicial sin venta está en la cartera con su saldo y sin enlace a ninguna venta', async () => {
    const m = await montar(['fin.credito.administrar']);
    m.ctl
      .expectOne(`${FIN}/por-cobrar?pagina=1&tamano=50`)
      .flush(pagina([{ ...DOC_SI, saldo: 417.63, referenciaAnterior: undefined }]));
    await m.esperar();
    const t = m.el.textContent ?? '';
    expect(t).toContain('$417.63');
    // Sin `referenciaAnterior`, la referencia es el folio (§14.3: el folio la lleva).
    expect(t).toContain('Saldo inicial · ANT-0001');
    expect(t).not.toContain('null');
    expect(m.el.querySelector('a[href]')).toBeNull();
  });

  it('vacío con filtro: lo dice', async () => {
    const m = await montar(['fin.credito.administrar']);
    m.ctl.expectOne(`${FIN}/por-cobrar?pagina=1&tamano=50`).flush(pagina([]));
    await m.esperar();
    expect(m.el.textContent).toContain('No hay documentos con ese filtro');
  });

  it('axe', async () => {
    const m = await montar(['fin.credito.administrar']);
    m.ctl.expectOne(`${FIN}/por-cobrar?pagina=1&tamano=50`).flush(pagina([DOC_1]));
    await m.esperar();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});

describe('Saldos a favor (IT-038; SPEC-FIN-001 §5.1, FR-FIN-012)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('el cliente es obligatorio; con él lista los saldos y el total que dijo el servidor', async () => {
    const ctl = configurar();
    await conSesion(ctl, permisos('fin.abono.registrar'));
    const f = TestBed.createComponent(SaldosFavor);
    f.detectChanges();
    await asentar(f);
    expect(f.nativeElement.querySelector('[data-falta-filtro]')).not.toBeNull();
    ctl.expectNone((r) => r.url.startsWith(`${FIN}/saldos-favor`));
    await elegirCliente(f, ctl, () => asentar(f));
    const q = ctl.expectOne((r) => r.url === `${FIN}/saldos-favor`);
    expect(q.request.params.get('terceroId')).toBe('t-1');
    expect(q.request.params.get('conSaldo')).toBe('true');
    q.flush({
      ...pagina([
        {
          id: 'sf-1',
          terceroId: 't-1',
          origen: { tipo: 'ven.devolucion', id: 'dv-9' },
          importe: 120,
          aplicado: 20,
          saldo: 100,
          estado: 'vigente',
          creadoEn: '2026-12-01T10:00:00-06:00',
        },
      ]),
      saldoTotal: 100,
    });
    await asentar(f);
    const t = f.nativeElement.textContent ?? '';
    expect(t).toContain('Devolución de una venta');
    expect(t).toContain('$100.00');
    expect(f.nativeElement.querySelector('[data-saldo-total]')?.textContent).toContain('$100.00');
  });

  async function conCliente(id: string) {
    const ctl = configurar();
    await conSesion(ctl, permisos('fin.abono.registrar'));
    const f = TestBed.createComponent(SaldosFavor);
    f.detectChanges();
    const elegir = async (t: string | null) => {
      (
        f.componentInstance as unknown as { clienteId: { set(v: string | null): void } }
      ).clienteId.set(t);
      await asentar(f);
    };
    await elegir(id);
    const el = f.nativeElement as HTMLElement;
    const total = () => el.querySelector('[data-saldo-total]')?.textContent ?? null;
    const pedido = (t: string) =>
      ctl.expectOne((r) => r.url === `${FIN}/saldos-favor` && r.params.get('terceroId') === t);
    return { f, ctl, elegir, total, pedido };
  }
  const saldos = (saldoTotal: number) => ({ ...pagina([]), saldoTotal });

  it('un saldo a favor inicial lleva la marca y la referencia anterior, no el código (§14.4)', async () => {
    const m = await conCliente('t-a');
    m.pedido('t-a').flush({ ...pagina([SALDO_FAVOR_SI]), saldoTotal: 50.2 });
    await asentar(m.f);
    const t = (m.f.nativeElement as HTMLElement).textContent ?? '';
    expect(t).toContain('Saldo inicial · ANT-0002');
    expect(t).not.toContain('fin.saldo_inicial');
  });

  it('H3: la respuesta tardía de otro cliente no pisa el total del cliente elegido', async () => {
    const m = await conCliente('t-a');
    const a = m.pedido('t-a');
    await m.elegir('t-b');
    m.pedido('t-b').flush(saldos(20));
    await asentar(m.f);
    a.flush(saldos(999));
    await asentar(m.f);
    expect(m.total()).toContain('$20.00');
  });

  it('H3: quitar el cliente o fallar la consulta no deja el total del cliente anterior', async () => {
    const m = await conCliente('t-a');
    m.pedido('t-a').flush(saldos(999));
    await asentar(m.f);
    await m.elegir(null);
    expect(m.total()).toBeNull();
    await m.elegir('t-b');
    expect(m.total()).toBeNull();
    m.pedido('t-b').flush({}, { status: 500, statusText: 'x' });
    await asentar(m.f);
    expect(m.total()).toBeNull();
  });

  it('H3: la respuesta que llega después de quitar el cliente no pone total', async () => {
    const m = await conCliente('t-a');
    const a = m.pedido('t-a');
    await m.elegir(null);
    a.flush(saldos(999));
    await asentar(m.f);
    expect(m.total()).toBeNull();
  });

  it('sin fin.abono.registrar lo dice', async () => {
    const ctl = configurar();
    await conSesion(ctl, permisos('fin.credito.administrar'));
    const f = TestBed.createComponent(SaldosFavor);
    f.detectChanges();
    await asentar(f);
    expect(f.nativeElement.textContent).toContain('No tienes permiso para ver saldos a favor');
  });
});

const ESTADO = {
  tercero: { id: 't-1', nombre: 'Cliente de prueba' },
  linea: { limite: 1000, diasPlazo: 15, estado: 'activa' },
  moneda: 'MXN',
  desde: null,
  hasta: null,
  saldoInicial: 0,
  movimientos: [
    {
      fecha: '2026-11-10T10:00:00-06:00',
      tipo: 'cargo',
      documento: { id: 'dc-1', folio: 'A-000101' },
      referencia: null,
      cargo: 500,
      abono: 0,
      saldo: 500,
    },
    {
      fecha: '2026-11-20T10:00:00-06:00',
      tipo: 'abono',
      documento: { id: 'dc-1', folio: 'A-000101' },
      referencia: 'AB-0001',
      cargo: 0,
      abono: 200,
      // El saldo corrido NO es 500 − 200 a propósito: se muestra lo que dice el servidor.
      saldo: 333.33,
    },
  ],
  saldoFinal: 333.33,
  documentosAbiertos: [
    {
      id: 'dc-1',
      folio: 'A-000101',
      fechaDocumento: '2026-11-10T10:00:00-06:00',
      importe: 500,
      saldo: 333.33,
      vence: '2026-11-25',
      diasVencido: 7,
    },
  ],
  saldoFavor: { saldo: 40 },
  vencido: { bloqueado: true, importe: 333.33 },
  disponible: 666.67,
};

describe('Estado de cuenta (IT-038; SPEC-FIN-001 §5.1, FR-FIN-005)', () => {
  afterEach(() => limpiar());

  async function montar(p = ['fin.abono.registrar']) {
    const ctl = configurar();
    await conSesion(ctl, permisos(...p));
    const f = TestBed.createComponent(EstadoDeCuenta);
    f.detectChanges();
    await asentar(f);
    return { f, ctl, el: f.nativeElement as HTMLElement, esperar: () => asentar(f) };
  }

  async function consultar(m: Awaited<ReturnType<typeof montar>>, estado: object = ESTADO) {
    await elegirCliente(m.f, m.ctl, m.esperar);
    boton(m.el, 'Consultar')?.click();
    await m.esperar();
    const q = m.ctl.expectOne((r) => r.url === `${FIN}/por-cobrar/estado-cuenta/t-1`);
    q.flush(estado);
    await m.esperar();
    return q;
  }

  it('criterio 6: muestra movimientos, saldo corrido y saldo final del servidor, sin recalcular nada', async () => {
    const m = await montar();
    await consultar(m);
    const filas = m.el.querySelectorAll('[data-movimiento]');
    expect(filas).toHaveLength(2);
    expect(filas[1].textContent).toContain('$333.33');
    expect(m.el.querySelector('[data-saldo-final]')?.textContent).toContain('$333.33');
    expect(m.el.querySelector('[data-disponible]')?.textContent).toContain('$666.67');
    expect(m.el.querySelector('[data-saldo-favor]')?.textContent).toContain('$40.00');
    expect(m.el.querySelector('[data-vencido]')?.textContent).toContain('$333.33');
    expect(m.el.querySelectorAll('[data-abierto]')).toHaveLength(1);
    expect(m.el.textContent).not.toContain('$300.00');
  });

  it('el cargo de un saldo inicial lleva su marca y referencia, en pantalla y al imprimir; su cancelación se distingue (§14.4)', async () => {
    const cargo = {
      fecha: '2026-10-01T00:00:00-06:00',
      tipo: 'cargo',
      documento: { id: 'dc-9', folio: 'ANT-0001' },
      origen: 'saldoInicial',
      cargo: 500.1,
      abono: 0,
      saldo: 500.1,
    };
    const estado = {
      ...ESTADO,
      movimientos: [cargo, { ...cargo, tipo: 'cancelacion', cargo: 0, abono: 500.1, saldo: 0 }],
    };
    const m = await montar();
    await consultar(m, estado);
    const filas = [...m.el.querySelectorAll('[data-movimiento]')].map((f) => f.textContent ?? '');
    expect(filas[0]).toContain('Saldo inicial · ANT-0001');
    expect(filas[0]).not.toContain('Venta a crédito');
    expect(filas[1]).toContain('Cancelación (saldo inicial)');
    expect(htmlDeEstadoDeCuenta(estado as never)).toContain('Saldo inicial · ANT-0001');
  });

  it('sin fechas no manda filtros; con fechas válidas manda desde y hasta; una fecha mala no consulta', async () => {
    const m = await montar();
    const q = await consultar(m);
    expect(q.request.params.keys()).toEqual([]);
    const campos = m.el.querySelectorAll('ui-campo input');
    escribir(campos[campos.length - 2], '2026-13-45');
    boton(m.el, 'Consultar')?.click();
    await m.esperar();
    expect(m.el.querySelector('[data-error-fechas]')).not.toBeNull();
    m.ctl.expectNone((r) => r.url.includes('/estado-cuenta/'));
    escribir(campos[campos.length - 2], '2026-11-01');
    escribir(campos[campos.length - 1], '2026-12-01');
    boton(m.el, 'Consultar')?.click();
    await m.esperar();
    const q2 = m.ctl.expectOne((r) => r.url === `${FIN}/por-cobrar/estado-cuenta/t-1`);
    expect(q2.request.params.get('desde')).toBe(new Date(2026, 10, 1).toISOString());
    expect(q2.request.params.get('hasta')).toBe(new Date(2026, 11, 2).toISOString());
    q2.flush(ESTADO);
  });

  it('sin línea de crédito lo dice; sin movimientos ni documentos abiertos también', async () => {
    const m = await montar();
    await consultar(m, { ...ESTADO, linea: null, movimientos: [], documentosAbiertos: [] });
    expect(m.el.querySelector('[data-sin-credito]')?.textContent).toContain(
      'no tiene crédito asignado',
    );
    expect(m.el.querySelector('[data-sin-movimientos]')).not.toBeNull();
    expect(m.el.querySelector('[data-sin-abiertos]')).not.toBeNull();
  });

  it('imprime una página con todo escapado y los importes del servidor; una falla de impresión se dice', async () => {
    const m = await montar();
    await consultar(m, { ...ESTADO, tercero: { id: 't-1', nombre: '<script>x</script>' } });
    const espiar = vi.spyOn(TestBed.inject(ImpresionServicio), 'imprimir').mockReturnValue(false);
    boton(m.el, 'Imprimir')?.click();
    await m.esperar();
    const html = espiar.mock.calls[0][0];
    expect(html).not.toContain('<script>x');
    expect(html).toContain('&lt;script&gt;');
    expect(html).toContain('$333.33');
    expect(m.el.querySelector('[data-error-impresion]')).not.toBeNull();
    expect(htmlDeEstadoDeCuenta(ESTADO as never)).toContain('Documentos abiertos');
  });

  it('sin permisos de FIN lo dice; un error se dice como error', async () => {
    const a = await montar(['ven.venta.crear']);
    expect(a.el.textContent).toContain('No tienes permiso para ver estados de cuenta');
    limpiar();
    TestBed.resetTestingModule();
    const b = await montar();
    await elegirCliente(b.f, b.ctl, b.esperar);
    boton(b.el, 'Consultar')?.click();
    await b.esperar();
    b.ctl
      .expectOne((r) => r.url === `${FIN}/por-cobrar/estado-cuenta/t-1`)
      .flush({}, { status: 500, statusText: 'x' });
    await b.esperar();
    expect(b.el.querySelector('[data-error]')).not.toBeNull();
    expect(LINEA.version).toBe(4);
  });

  it('axe', async () => {
    const m = await montar();
    await consultar(m);
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});
