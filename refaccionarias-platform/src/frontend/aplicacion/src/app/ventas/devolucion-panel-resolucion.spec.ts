import { TestBed } from '@angular/core/testing';
import {
  asentar,
  configurar,
  conSesion,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { FORMAS_URL, MOTIVOS_URL, POS, VEN } from '../../pruebas/ven';
import { DevolucionPanel } from './devolucion-panel';

// IT-980 (hueco de IT-963), BR-VEN-009: el envío no termina hasta que el panel resolvió la respuesta.
// Se retiene la lectura del detalle (`obtenerDevolucion`) y se observa el estado intermedio.
const PAGOS = `${POS}/reembolsos/pagos-reembolsables`;
const REEMBOLSOS = `${POS}/reembolsos`;
const DEVOLUCIONES = `${VEN}/devoluciones`;
const CALCULAR = `${VEN}/devoluciones/calcular`;
const BANDERAS = { banderas: { venPos: true, devoluciones: true, anticipos: true } };
const MOTIVO = {
  id: 'mo-1',
  clave: 'M1',
  descripcion: 'Motivo de prueba',
  tipo: 'devolucionVenta',
  activo: true,
};
const EFECTIVO = {
  pagoId: 'pg-1',
  formaPagoId: 'f-1',
  descripcion: 'Efectivo',
  importe: 306.24,
  cambio: 0,
  reembolsado: 0,
  reembolsable: 306.24,
};
const DOC = {
  id: 'doc-1',
  folio: 'A-000123',
  estado: 'confirmado',
  cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
  vendedor: { id: 'u-1', nombre: 'Vendedora de prueba' },
  moneda: 'MXN',
  total: 306.24,
  saldoPorPagar: 0,
  version: 3,
  lineas: [
    {
      id: 'l-1',
      codigo: 'COD-001',
      descripcion: 'Concepto de prueba uno',
      cantidad: 3,
      cantidadDevuelta: 2,
      importe: 306.24,
      almacenId: 'al-1',
    },
  ],
};
const CALCULO = {
  documentoId: 'doc-1',
  folio: 'A-000123',
  fechaDocumento: '2026-12-02',
  diasTranscurridos: 1,
  plazoDias: 14,
  fueraDePlazo: false,
  lineas: [
    {
      lineaId: 'l-1',
      vendida: 3,
      devueltaAntes: 2,
      devolvible: 1,
      cantidad: 1,
      importe: 117.5,
      base: 101.29,
      impuestos: [],
      destino: 'vendible',
    },
  ],
  importeDevolucion: 117.5,
  desglose: {
    absorbidoPorSaldoPendiente: 0,
    absorbidoPorCredito: 0,
    aResolver: 117.5,
    aPagosDeCaja: 117.5,
    aSaldoFavorAplicado: 0,
    aAnticipos: 0,
  },
  requiereAutorizacion: [],
  version: 3,
};
const REGISTRADA = {
  id: 'de-1',
  folio: 'D-000001',
  importeDevolucion: 117.5,
  reembolso: 0,
  desglose: CALCULO.desglose,
  devueltoTotal: false,
  version: 4,
};
const SIN_RED = { status: 0, statusText: 'x' };
const TURNO = { abierto: true, deDiaAnterior: false };

interface Panel {
  motivoId: { set(v: string): void };
  destinos: { set(v: object): void };
  resolucion: { set(v: string): void };
  resultado: () => unknown;
  devolver(): Promise<void>;
  reintentar(): Promise<void>;
}

describe('IT-980 BR-VEN-009: el envío espera a que el panel resuelva la respuesta', () => {
  let restaurar: () => void;
  beforeEach(() => {
    localStorage.clear();
    restaurar = simularMedidasDeTabla();
  });
  afterEach(() => {
    vi.restoreAllMocks();
    limpiar();
    restaurar();
    localStorage.clear();
  });

  async function montar(conCaja: boolean) {
    const ctl = configurar([], BANDERAS);
    await conSesion(
      ctl,
      permisos('ven.venta.crear', 'ven.devolucion.registrar', 'pos.cobro.registrar'),
    );
    const f = TestBed.createComponent(DevolucionPanel);
    f.componentRef.setInput('doc', DOC);
    f.detectChanges();
    ctl.expectOne((r) => r.url === MOTIVOS_URL).flush(pagina([MOTIVO]));
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    const c = f.componentInstance as unknown as Panel;
    c.resolucion.set(conCaja ? 'reembolso' : 'saldoFavor');
    c.destinos.set({ 'l-1': 'vendible' });
    escribir(el.querySelector('[data-devolver]'), '1');
    await asentar(f);
    await vi.waitFor(() => ctl.expectOne(CALCULAR).flush(CALCULO));
    await asentar(f);
    if (conCaja) {
      ctl.expectOne((r) => r.url === PAGOS).flush({ pagos: [EFECTIVO], turnoActual: TURNO });
      ctl.expectOne((r) => r.url === FORMAS_URL).flush(pagina([{ id: 'f-1', clave: 'f-1' }]));
      await asentar(f);
    }
    c.motivoId.set('mo-1');
    await asentar(f);
    return { f, ctl, c };
  }

  /** Marca cuándo termina una promesa, sin esperas fijas. */
  const vigilar = (p: Promise<void>) => {
    const estado = { terminada: false };
    void p.then(() => (estado.terminada = true));
    return estado;
  };
  const alcanzar = async (f: Parameters<typeof asentar>[0]) => {
    await asentar(f);
    await Promise.resolve();
  };
  const lecturaDelDetalle = (ctl: ReturnType<typeof configurar>) =>
    ctl.expectOne((r) => r.method === 'GET' && r.url.startsWith(`${DEVOLUCIONES}/`));

  it('BR-VEN-009 con reembolso: mientras se lee el detalle, devolver() sigue pendiente y no hay resultado', async () => {
    const { f, ctl, c } = await montar(true);
    const envio = vigilar(c.devolver());
    await vi.waitFor(() =>
      ctl
        .expectOne(REEMBOLSOS)
        .flush({ codigo: 'pos.pago.ya_registrado' }, { status: 409, statusText: 'x' }),
    );
    const lectura = await vi.waitFor(() => lecturaDelDetalle(ctl));
    await alcanzar(f);
    expect(envio.terminada).toBe(false);
    expect(c.resultado()).toBeNull();
    lectura.flush(REGISTRADA);
    await vi.waitFor(() => expect(envio.terminada).toBe(true));
    expect(c.resultado()).toEqual(REGISTRADA);
  });

  it('BR-VEN-009 sin caja: mientras se lee el detalle, devolver() sigue pendiente y no hay resultado', async () => {
    const { f, ctl, c } = await montar(false);
    const envio = vigilar(c.devolver());
    await vi.waitFor(() =>
      ctl
        .expectOne((r) => r.method === 'POST' && r.url === DEVOLUCIONES)
        .flush({ codigo: 'ven.devolucion.ya_registrada' }, { status: 409, statusText: 'x' }),
    );
    const lectura = await vi.waitFor(() => lecturaDelDetalle(ctl));
    await alcanzar(f);
    expect(envio.terminada).toBe(false);
    expect(c.resultado()).toBeNull();
    lectura.flush(REGISTRADA);
    await vi.waitFor(() => expect(envio.terminada).toBe(true));
    expect(c.resultado()).toEqual(REGISTRADA);
  });

  it('BR-VEN-009 reintento: tras perder la respuesta, reintentar() espera a la lectura del detalle', async () => {
    const { f, ctl, c } = await montar(true);
    const primero = vigilar(c.devolver());
    await vi.waitFor(() => ctl.expectOne(REEMBOLSOS).error(new ProgressEvent('error'), SIN_RED));
    await asentar(f);
    expect(primero.terminada).toBe(true);
    const reintento = vigilar(c.reintentar());
    await vi.waitFor(() =>
      ctl
        .expectOne(REEMBOLSOS)
        .flush({ codigo: 'pos.pago.ya_registrado' }, { status: 409, statusText: 'x' }),
    );
    const lectura = await vi.waitFor(() => lecturaDelDetalle(ctl));
    await alcanzar(f);
    expect(reintento.terminada).toBe(false);
    expect(c.resultado()).toBeNull();
    lectura.flush(REGISTRADA);
    await vi.waitFor(() => expect(reintento.terminada).toBe(true));
    expect(c.resultado()).toEqual(REGISTRADA);
  });
});
