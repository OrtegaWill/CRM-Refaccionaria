import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { POS, configurarVen, responderFormas } from '../../pruebas/ven';
import { mostrarFecha } from '../ter-cat/comun';
import { Pendientes } from './pendientes';

const URL = `${POS}/pendientes-cobro?pagina=1&tamano=50`;
const DOC = {
  documentoTipo: 'ven.documento',
  documentoId: 'doc-1',
  folio: 'A-000777',
  cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
  vendedor: { id: 'u-2', nombre: 'Vendedor de prueba' },
  total: 500,
  saldoPorPagar: 500,
  creadoEn: '2026-12-02T09:30:00-06:00',
  origenTipo: 'ven.documento',
};

async function montar(p = ['pos.cobro.registrar']) {
  const ctl = configurarVen();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Pendientes);
  f.detectChanges();
  if (p.includes('pos.cobro.registrar')) ctl.expectOne(URL).flush(pagina([DOC]));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
type M = Awaited<ReturnType<typeof montar>>;

async function abrirCobro(m: M) {
  boton(m.el, 'Cobrar A-000777')?.click();
  await asentar(m.f);
  responderFormas(m.ctl);
  await asentar(m.f);
}
const enviar = async (m: M) => {
  (capa().querySelector('app-cobro-dialogo form') as HTMLFormElement).requestSubmit();
  await asentar(m.f);
};

describe('Pendientes de cobro (IT-033; SPEC-POS-001 §5.1, criterios 3 y 4)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
    localStorage.clear();
  });

  it('lista los documentos que otra persona dejó, con folio, cliente, quién los dejó y el saldo', async () => {
    const m = await montar();
    const t = m.el.textContent ?? '';
    expect(t).toContain('A-000777');
    expect(t).toContain('Vendedor de prueba');
    expect(t).toContain('$500.00');
  });

  it('IT-054: la columna de acciones pesa 3 para que «Cobrar» y «Saldo a favor» no queden cortados a 1280 px', async () => {
    const m = await montar();
    const cols = (
      m.f.componentInstance as unknown as { columnas(): { clave: string; peso?: number }[] }
    ).columnas();
    expect(cols.find((c) => c.clave === 'acciones')?.peso).toBe(3);
  });

  it('sin permiso de cobrar lo dice y no pide nada', async () => {
    const m = await montar(['ven.venta.crear']);
    expect(m.el.textContent).toContain('No tienes permiso para cobrar');
  });

  it('cobra en partes: POST /pos/cobros con el documento y los pagos; un cobro menor al saldo es válido', async () => {
    const m = await montar();
    await abrirCobro(m);
    escribir(campoPorEtiqueta(capa(), 'Efectivo'), '200');
    await asentar(m.f);
    await enviar(m);
    const q = m.ctl.expectOne(`${POS}/cobros`);
    expect(q.request.body).toEqual({
      documentoTipo: 'ven.documento',
      documentoId: 'doc-1',
      pagos: [{ pagoId: expect.any(String), formaPagoId: 'EFE', importe: 200 }],
    });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({
      documentoTipo: 'ven.documento',
      documentoId: 'doc-1',
      folio: 'A-000777',
      aplicado: 200,
      cambio: 0,
      saldoPorPagar: 300,
      pagado: false,
      pagos: [],
      turnoId: 't-1',
    });
    await asentar(m.f);
    expect(capa().textContent).toContain('Falta por cobrar $300.00');
  });

  it('criterio 4: la segunda caja ve que ya no hay saldo y quién cobró (cobradoPor, caja y cobradoEn del 422); no se registra nada', async () => {
    const m = await montar();
    await abrirCobro(m);
    await enviar(m);
    m.ctl.expectOne(`${POS}/cobros`).flush(
      {
        codigo: 'ven.documento.sin_saldo',
        saldoPorPagar: 0,
        cobradoPor: { id: 'u-9', nombre: 'Cajero de la otra caja' },
        caja: { id: 'cj-2', clave: 'C2', nombre: 'Caja dos' },
        cobradoEn: '2026-12-02T10:15:00-06:00',
      },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    // Ya no se consulta el comprobante para saber quién cobró: lo dice el error.
    m.ctl.expectNone((r) => r.url.includes('/comprobantes/'));
    for (const q of m.ctl.match(URL)) q.flush(pagina([]));
    await asentar(m.f);
    const aviso = m.el.querySelector('[data-otra-caja]')?.textContent ?? '';
    expect(aviso).toContain('ya no tiene saldo');
    expect(aviso).toContain('Cajero de la otra caja');
    expect(aviso).toContain('Caja dos');
    // La pantalla muestra la hora en la zona local: lo esperado sale de la misma utilidad.
    expect(aviso).toContain(mostrarFecha('2026-12-02T10:15:00-06:00').slice(11));
    expect(aviso).toContain('$0.00');
    expect(capa().querySelector('app-cobro-dialogo')).toBeNull();
  });

  it('la moneda sale del documento que manda el servidor, no de una constante', async () => {
    const ctl = configurarVen();
    await conSesion(ctl, permisos('pos.cobro.registrar'));
    const f = TestBed.createComponent(Pendientes);
    f.detectChanges();
    ctl.expectOne(URL).flush(pagina([{ ...DOC, moneda: 'USD' }]));
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.textContent).toContain('500.00 USD');
    boton(el, 'Cobrar A-000777')?.click();
    await asentar(f);
    responderFormas(ctl);
    await asentar(f);
    expect(capa().querySelector('[data-total]')?.textContent).toContain('500.00 USD');
  });

  it('respuesta perdida al cobrar un documento: reintenta con la misma clave y consulta el pago por su id', async () => {
    const m = await montar();
    await abrirCobro(m);
    await enviar(m);
    const original = m.ctl.expectOne(`${POS}/cobros`);
    original.error(new ProgressEvent('error'));
    await asentar(m.f);
    (capa().querySelector('[data-reintentar]') as HTMLButtonElement).click();
    await asentar(m.f);
    const otra = m.ctl.expectOne(`${POS}/cobros`);
    expect(otra.request.headers.get('Idempotency-Key')).toBe(
      original.request.headers.get('Idempotency-Key'),
    );
    expect(otra.request.body).toEqual(original.request.body);
    otra.error(new ProgressEvent('error'));
    await asentar(m.f);
    (capa().querySelector('[data-consultar]') as HTMLButtonElement).click();
    await asentar(m.f);
    const pagoId = original.request.body.pagos[0].pagoId;
    m.ctl.expectOne(`${POS}/pagos/${pagoId}`).flush({
      pagoId,
      formaPagoId: 'EFE',
      importe: 500,
      cambio: 0,
      documentoTipo: 'ven.documento',
      documentoId: 'doc-1',
    });
    await asentar(m.f);
    m.ctl.expectNone(`${POS}/cobros`);
    expect(capa().textContent).toContain('Cobro registrado');
  });

  it('axe', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});

// El dueño de la pestaña vive en la memoria de sesión: cada prueba empieza sin nada guardado.
afterEach(() => sessionStorage.clear());
