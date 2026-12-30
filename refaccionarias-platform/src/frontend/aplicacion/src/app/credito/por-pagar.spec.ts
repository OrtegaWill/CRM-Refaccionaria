import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { PorPagar } from './por-pagar';

const FIN = `${API}/fin`;
const LISTA = `${FIN}/por-pagar?pagina=1&tamano=50`;
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const esperarMs = (ms: number) => new Promise((r) => setTimeout(r, ms));
const ADMIN = ['fin.cxp.administrar'];

// Datos inventados. El saldo NO es importe menos lo aplicado a propósito: la pantalla muestra lo que dice el servidor.
const DOC_A = {
  id: 'dp-1',
  proveedorId: 'pv-1',
  proveedor: { id: 'pv-1', nombre: 'Proveedor de prueba' },
  origen: { tipo: 'com.documento', id: 'o-1' },
  folioProveedor: 'FP-0001',
  fechaDocumento: '2026-11-01',
  vence: '2026-11-30',
  fechaProgramada: null,
  importe: 2417.63,
  saldo: 1203.41,
  vencido: true,
  diasVencido: 6,
  estado: 'abierto',
  moneda: 'MXN',
  sucursalId: 's-1',
  version: 3,
};
const DOC_B = {
  ...DOC_A,
  id: 'dp-2',
  folioProveedor: 'FP-0002',
  vence: '2026-12-20',
  fechaProgramada: '2026-12-18',
  importe: 100,
  saldo: 0,
  vencido: false,
  diasVencido: 0,
  estado: 'saldado',
  version: 1,
};
const DETALLE = {
  ...DOC_A,
  aplicaciones: [
    {
      id: 'ap-1',
      tipo: 'saldoFavor',
      origenTipo: 'com.documento',
      origenId: 'o-1',
      importe: 2417.63,
      creadoEn: '2026-11-01T10:00:00-06:00',
    },
    {
      id: 'ap-2',
      tipo: 'pago',
      origenTipo: 'fin.pago_proveedor',
      origenId: 'pg-1',
      importe: 1214.22,
      creadoEn: '2026-11-15T10:00:00-06:00',
    },
  ],
};

describe('Por pagar y vencimientos (IT-405; SPEC-FIN-002 §5.2, US-FIN-011)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function montar(p: string[] = ADMIN) {
    const ctl = configurar();
    await conSesion(ctl, permisos(...p));
    const f = TestBed.createComponent(PorPagar);
    f.detectChanges();
    await asentar(f);
    return { f, ctl, el: f.nativeElement as HTMLElement, esperar: () => asentar(f) };
  }
  type M = Awaited<ReturnType<typeof montar>>;

  async function conLista(p: string[] = ADMIN) {
    const m = await montar(p);
    m.ctl.expectOne(LISTA).flush(pagina([DOC_A, DOC_B]));
    await m.esperar();
    return m;
  }

  async function abrirPrimero(m: M, respuesta: object = DETALLE) {
    const celda = m.el
      .querySelectorAll('[role="row"]')[1]
      ?.querySelector('[role="gridcell"], [role="cell"], div');
    celda?.dispatchEvent(new MouseEvent('dblclick', { bubbles: true }));
    await m.esperar();
    m.ctl.expectOne(`${FIN}/por-pagar/dp-1`).flush(respuesta);
    await m.esperar();
  }

  it('AC-FIN-002 lista lo que vence primero con saldo y días vencidos del servidor, sin recalcular', async () => {
    const m = await conLista();
    const t = m.el.textContent ?? '';
    expect(t).toContain('Proveedor de prueba');
    expect(t).toContain('FP-0001');
    expect(t).toContain('$2,417.63');
    expect(t).toContain('$1,203.41');
    expect(t).toContain('6 días');
    expect(t).toContain('Vencido');
    expect(t).toContain('2026-12-18');
    expect(t).toContain('Saldado');
  });

  it('con solo fin.cxp.consultar también lista (DN-25)', async () => {
    const m = await conLista(['fin.cxp.consultar']);
    expect(m.el.textContent).toContain('FP-0001');
  });

  it('sin permiso de por pagar lo dice y no consulta nada', async () => {
    const m = await montar(['fin.abono.registrar']);
    expect(m.el.textContent).toContain('No tiene permiso para ver lo que se debe a proveedores');
    m.ctl.expectNone((r) => r.url.startsWith(`${FIN}/por-pagar`));
  });

  it('un error del servidor se dice como error, no como lista vacía', async () => {
    const m = await montar();
    m.ctl.expectOne(LISTA).flush({}, { status: 500, statusText: 'x' });
    await m.esperar();
    expect(m.el.querySelector('[data-error]')).not.toBeNull();
    expect(m.el.textContent).not.toContain('No hay documentos');
  });

  it('una lista vacía lo dice', async () => {
    const m = await montar();
    m.ctl.expectOne(LISTA).flush(pagina([]));
    await m.esperar();
    expect(m.el.textContent).toContain('No hay documentos con ese filtro');
  });

  it('el filtro «Vencidos» y «Vence hasta» viajan con los nombres del contrato', async () => {
    const m = await conLista();
    escribir(campoPorEtiqueta(m.el, 'Vence hasta'), '2026-12-31');
    await m.esperar();
    const q = m.ctl.expectOne((r) => r.url === `${FIN}/por-pagar`);
    expect(q.request.params.get('venceHasta')).toBe('2026-12-31');
    expect(q.request.params.get('vencidos')).toBeNull();
    q.flush(pagina([DOC_A]));
    await m.esperar();
    (
      Array.from(m.el.querySelectorAll('ui-segmentado [role="radio"], ui-segmentado button')).find(
        (b) => b.textContent?.trim() === 'Vencidos',
      ) as HTMLElement
    ).click();
    await m.esperar();
    const v = m.ctl.expectOne((r) => r.url === `${FIN}/por-pagar`);
    expect(v.request.params.get('vencidos')).toBe('true');
    expect(v.request.params.get('venceHasta')).toBe('2026-12-31');
    v.flush(pagina([DOC_A]));
  });

  it('una fecha que no es real no se consulta y se dice en su campo', async () => {
    const m = await conLista();
    escribir(campoPorEtiqueta(m.el, 'Programado hasta'), '2026-13-45');
    await m.esperar();
    m.ctl.expectNone((r) => r.url.startsWith(`${FIN}/por-pagar`));
    expect(m.el.textContent).toContain('Escriba una fecha real');
  });

  it('el detalle muestra las aplicaciones y programar manda solo fechaProgramada y version, con Idempotency-Key', async () => {
    const m = await conLista();
    await abrirPrimero(m);
    const p = panel();
    expect(p.querySelectorAll('[data-aplicacion]')).toHaveLength(2);
    expect(p.textContent).toContain('$1,214.22');
    expect(p.textContent).toContain('Pago');
    escribir(campoPorEtiqueta(p, 'Fecha de pago programada'), '2026-12-31');
    (p.querySelector('[data-guardar]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${FIN}/por-pagar/dp-1/programacion`);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({ fechaProgramada: '2026-12-31', version: 3 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ ...DOC_A, fechaProgramada: '2026-12-31', version: 4 });
    await m.esperar();
    // Al cerrar, la lista se relee.
    m.ctl.expectOne(LISTA).flush(pagina([DOC_A]));
  });

  it('quitar la programación manda null', async () => {
    const m = await conLista();
    await abrirPrimero(m, { ...DETALLE, fechaProgramada: '2026-12-18' });
    const p = panel();
    escribir(campoPorEtiqueta(p, 'Fecha de pago programada'), '');
    (p.querySelector('[data-guardar]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${FIN}/por-pagar/dp-1/programacion`);
    expect(q.request.body).toEqual({ fechaProgramada: null, version: 3 });
    q.flush({ ...DOC_A, version: 4 });
    await m.esperar();
    m.ctl.match(() => true);
  });

  it('una fecha no real no se envía y se dice en su campo', async () => {
    const m = await conLista();
    await abrirPrimero(m);
    escribir(campoPorEtiqueta(panel(), 'Fecha de pago programada'), '31/12/2026');
    (panel().querySelector('[data-guardar]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl.expectNone(`${FIN}/por-pagar/dp-1/programacion`);
    expect(panel().textContent).toContain('Escriba una fecha real');
  });

  it('AC-1306-1: la fecha programada tiene calendario; una fecha imposible no se guarda y el calendario la pone', async () => {
    const m = await conLista();
    await abrirPrimero(m);
    const cal = panel().querySelector('input[data-calendario]') as HTMLInputElement | null;
    expect(cal).not.toBeNull();
    expect(cal?.type).toBe('date');
    escribir(campoPorEtiqueta(panel(), 'Fecha de pago programada'), '2026-02-30');
    (panel().querySelector('[data-guardar]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl.expectNone(`${FIN}/por-pagar/dp-1/programacion`);
    expect(panel().textContent).toContain(
      'Escriba una fecha real con el formato AAAA-MM-DD, por ejemplo 2026-12-31.',
    );
    // Elegida en el calendario, la fecha queda escrita en el campo y se guarda.
    cal!.value = '2026-12-31';
    cal!.dispatchEvent(new Event('change'));
    await m.esperar();
    expect(campoPorEtiqueta(panel(), 'Fecha de pago programada')?.value).toBe('2026-12-31');
    (panel().querySelector('[data-guardar]') as HTMLButtonElement).click();
    await m.esperar();
    expect(m.ctl.expectOne(`${FIN}/por-pagar/dp-1/programacion`).request.body).toEqual({
      fechaProgramada: '2026-12-31',
      version: 3,
    });
    m.ctl.match(() => true);
  });

  it('con solo fin.cxp.consultar el detalle no ofrece programar', async () => {
    const m = await conLista(['fin.cxp.consultar']);
    await abrirPrimero(m);
    expect(panel().querySelector('[data-guardar]')).toBeNull();
    expect(campoPorEtiqueta(panel(), 'Fecha de pago programada')).toBeNull();
    expect(panel().querySelectorAll('[data-aplicacion]')).toHaveLength(2);
  });

  it('un documento saldado no se programa', async () => {
    const m = await conLista();
    await abrirPrimero(m, { ...DETALLE, estado: 'saldado', saldo: 0, vencido: false });
    expect(panel().querySelector('[data-guardar]')).toBeNull();
  });

  it('409 de versión: no se reenvía, se vuelve a leer y se conserva lo escrito', async () => {
    const m = await conLista();
    await abrirPrimero(m);
    escribir(campoPorEtiqueta(panel(), 'Fecha de pago programada'), '2026-12-31');
    (panel().querySelector('[data-guardar]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl
      .expectOne(`${FIN}/por-pagar/dp-1/programacion`)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await m.esperar();
    m.ctl.expectNone(`${FIN}/por-pagar/dp-1/programacion`);
    m.ctl.expectOne(`${FIN}/por-pagar/dp-1`).flush({ ...DETALLE, version: 4 });
    await m.esperar();
    expect(panel().textContent).toContain('Otra persona cambió este documento');
    expect(campoPorEtiqueta(panel(), 'Fecha de pago programada')?.value).toBe('2026-12-31');
    (panel().querySelector('[data-guardar]') as HTMLButtonElement).click();
    await m.esperar();
    expect(m.ctl.expectOne(`${FIN}/por-pagar/dp-1/programacion`).request.body).toEqual({
      fechaProgramada: '2026-12-31',
      version: 4,
    });
  });

  it('respuesta perdida: se repite el mismo envío con la misma clave y el campo queda bloqueado', async () => {
    const m = await conLista();
    await abrirPrimero(m);
    escribir(campoPorEtiqueta(panel(), 'Fecha de pago programada'), '2026-12-31');
    (panel().querySelector('[data-guardar]') as HTMLButtonElement).click();
    await m.esperar();
    const q1 = m.ctl.expectOne(`${FIN}/por-pagar/dp-1/programacion`);
    q1.error(new ProgressEvent('error'));
    await m.esperar();
    expect(panel().querySelector('[data-por-confirmar]')).not.toBeNull();
    expect(campoPorEtiqueta(panel(), 'Fecha de pago programada')?.disabled).toBe(true);
    expect((panel().querySelector('input[data-calendario]') as HTMLInputElement).disabled).toBe(
      true,
    );
    boton(panel(), 'Reintentar')?.click();
    await m.esperar();
    const q2 = m.ctl.expectOne(`${FIN}/por-pagar/dp-1/programacion`);
    expect(q2.request.body).toEqual(q1.request.body);
    expect(q2.request.headers.get('Idempotency-Key')).toBe(
      q1.request.headers.get('Idempotency-Key'),
    );
  });

  it('con el envío en vuelo, Esc pide confirmar antes de cerrar', async () => {
    const m = await conLista();
    await abrirPrimero(m);
    escribir(campoPorEtiqueta(panel(), 'Fecha de pago programada'), '2026-12-31');
    (panel().querySelector('[data-guardar]') as HTMLButtonElement).click();
    await m.esperar();
    (capa().querySelector('.cdk-overlay-pane') as HTMLElement).dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true }),
    );
    await esperarMs(30);
    await m.esperar();
    expect(capa().querySelector('[role="alertdialog"]')?.textContent).toContain(
      'La programación pudo quedar guardada',
    );
    m.ctl.match(() => true);
  });

  it('axe: la lista y el detalle', async () => {
    const m = await conLista();
    expect(await violacionesAxe(m.el)).toEqual([]);
    await abrirPrimero(m);
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});
