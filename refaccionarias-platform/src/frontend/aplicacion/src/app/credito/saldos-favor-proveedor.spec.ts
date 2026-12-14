import { TestBed } from '@angular/core/testing';
import { NotificacionServicio } from '@ui';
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
import { elegirOpcion } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import {
  SALDO_FAVOR_PROVEEDOR as SF,
  SALDO_FAVOR_PROVEEDOR_DETALLE as DETALLE,
  aplicacionSfp,
  documentoPorPagarSfp as doc,
} from './datos-de-prueba';
import { SaldosFavorProveedor } from './saldos-favor-proveedor';

const FIN = `${API}/fin`;
const LISTA = `${FIN}/saldos-favor-proveedor?pagina=1&tamano=50&conSaldo=true`;
const UNO = `${FIN}/saldos-favor-proveedor/sf-1`;
const APLICAR = `${FIN}/saldos-favor-proveedor/aplicar`;
const REVERTIR = `${FIN}/saldos-favor-proveedor/aplicaciones/ap-1/revertir`;
const DOCS = `${FIN}/por-pagar?pagina=1&tamano=200&proveedorId=pv-1&estado=abierto`;
const ADMIN = ['fin.cxp.administrar'];
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const dialogo = () => document.querySelector('.ui-dialogo') as HTMLElement;
const esperarMs = (ms: number) => new Promise((r) => setTimeout(r, ms));
const MOTIVO = {
  id: 'mo-7',
  clave: 'M7',
  descripcion: 'Motivo de prueba',
  activo: true,
  version: 1,
  tipo: 'reversaPagoProveedor',
};
const motivos = (r: { url: string; params: { get(k: string): string | null } }) =>
  r.url === `${API}/core/catalogos/motivos` && r.params.get('tipo') === 'reversaPagoProveedor';

describe('Saldos a favor de proveedores: aplicar y revertir (IT-631; SPEC-FIN-002 §5.2)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function montar(p: string[] = ADMIN) {
    const ctl = configurar();
    await conSesion(ctl, permisos(...p));
    const f = TestBed.createComponent(SaldosFavorProveedor);
    f.detectChanges();
    await asentar(f);
    return { f, ctl, el: f.nativeElement as HTMLElement, esperar: () => asentar(f) };
  }
  type M = Awaited<ReturnType<typeof montar>>;

  async function conDetalle(p: string[] = ADMIN, detalle: object = DETALLE) {
    const m = await montar(p);
    m.ctl.expectOne(LISTA).flush(pagina([SF]));
    await m.esperar();
    (m.el.querySelector('[data-ver]') as HTMLButtonElement).click();
    await m.esperar();
    await esperarMs(30);
    m.ctl.expectOne(UNO).flush(detalle);
    await m.esperar();
    return m;
  }

  async function abrirAplicar(m: M, docs: object[]) {
    (panel().querySelector('[data-aplicar]') as HTMLButtonElement).click();
    await m.esperar();
    await esperarMs(30);
    m.ctl.expectOne(DOCS).flush(pagina(docs, 200));
    await m.esperar();
  }

  async function capturar(m: M, importe: string) {
    await elegirOpcion(m.esperar, dialogo(), 'Documento por pagar', 'FP-20');
    escribir(campoPorEtiqueta(dialogo(), 'Importe a aplicar'), importe);
    await m.esperar();
  }

  const enviar = async (m: M) => {
    (dialogo().querySelector('[data-guardar]') as HTMLButtonElement).click();
    await m.esperar();
  };

  async function abrirReversa(m: M, lista: object[] = [MOTIVO]) {
    const botones = panel().querySelectorAll('[data-revertir]');
    expect(botones).toHaveLength(1);
    (botones[0] as HTMLButtonElement).click();
    await m.esperar();
    await esperarMs(30);
    m.ctl.expectOne(motivos).flush(pagina(lista, 200));
    await m.esperar();
  }

  /** Tras aplicar o revertir: el saldo a favor y la lista se vuelven a leer del servidor. */
  async function seReleen(m: M) {
    await esperarMs(400);
    await m.esperar();
    m.ctl.expectOne(UNO).flush({ ...DETALLE, saldo: 217.41, aplicado: 682.59 });
    m.ctl.expectOne(LISTA).flush(pagina([{ ...SF, saldo: 217.41, aplicado: 682.59 }]));
    await m.esperar();
    expect(panel().querySelector('[data-saldo]')?.textContent).toContain('$217.41');
    expect(m.el.textContent).toContain('$217.41');
    expect(m.el.textContent).not.toContain('$517.37');
  }

  it('lista con saldo por omisión, con los importes del servidor (sin recalcular)', async () => {
    const m = await montar();
    m.ctl.expectOne(LISTA).flush(pagina([SF]));
    await m.esperar();
    const t = m.el.textContent ?? '';
    expect(t).toContain('Proveedor de prueba');
    expect(t).toContain('Nota de crédito del proveedor');
    expect(t).toContain('$382.63');
    expect(t).toContain('$517.37');
  });

  it('sin fin.cxp.administrar ni consultar no hay lista ni se consulta', async () => {
    const m = await montar(['fin.abono.registrar']);
    expect(m.el.textContent).toContain('No tienes permiso para ver los saldos a favor');
    m.ctl.expectNone((r) => r.url.startsWith(`${FIN}/saldos-favor-proveedor`));
  });

  it('un error del servidor se dice como error', async () => {
    const m = await montar();
    m.ctl.expectOne(LISTA).flush({}, { status: 500, statusText: 'x' });
    await m.esperar();
    expect(m.el.querySelector('[data-error]')).not.toBeNull();
  });

  it('mutación 3: con solo fin.cxp.consultar se ve el detalle, pero no se aplica ni se revierte', async () => {
    await conDetalle(['fin.cxp.consultar']);
    expect(panel().textContent).toContain('FP-10');
    expect(panel().querySelector('[data-aplicar]')).toBeNull();
    expect(panel().querySelector('[data-revertir]')).toBeNull();
  });

  it('mutación 5: el detalle enseña vigente, revertida y reversa; solo la vigente se puede revertir', async () => {
    await conDetalle();
    const filas = panel().querySelectorAll('[data-aplicacion]');
    expect(filas).toHaveLength(3);
    expect(filas[0].textContent).toContain('Vigente');
    expect(filas[0].querySelector('[data-revertir]')).not.toBeNull();
    expect(filas[1].textContent).toContain('Revertida');
    expect(filas[1].querySelector('[data-revertir]')).toBeNull();
    expect(filas[2].textContent).toContain('Reversa');
    expect(filas[2].querySelector('[data-revertir]')).toBeNull();
  });

  it('sin saldo no se ofrece aplicar', async () => {
    await conDetalle(ADMIN, { ...DETALLE, saldo: 0, aplicado: 900 });
    expect(panel().querySelector('[data-aplicar]')).toBeNull();
  });

  it('mutación 2: solo se ofrecen documentos abiertos, con saldo, del mismo proveedor', async () => {
    const m = await conDetalle();
    await abrirAplicar(m, [
      doc('d-20', 'FP-20', 800),
      doc('d-21', 'FP-21', 400, { proveedorId: 'pv-9' }),
      doc('d-22', 'FP-22', 0, { estado: 'saldado' }),
    ]);
    const s = dialogo().querySelector('ui-selector [role="combobox"]') as HTMLElement;
    s.click();
    await m.esperar();
    const opciones = Array.from(
      document.querySelectorAll('.cdk-overlay-container [role="option"]'),
    ).map((o) => o.textContent ?? '');
    expect(opciones).toHaveLength(1);
    expect(opciones[0]).toContain('FP-20');
  });

  it('aplicar (mutación 4): cuerpo exacto con Idempotency-Key; al terminar se releen saldo y lista', async () => {
    const m = await conDetalle();
    await abrirAplicar(m, [doc('d-20', 'FP-20', 800)]);
    await capturar(m, '0.30');
    await enviar(m);
    const q = m.ctl.expectOne(APLICAR);
    expect(q.request.method).toBe('POST');
    const c = q.request.body as Record<string, unknown>;
    expect(Object.keys(c).sort()).toEqual([
      'documentoPorPagarId',
      'importe',
      'operacionId',
      'saldoFavorId',
    ]);
    expect(c['saldoFavorId']).toBe('sf-1');
    expect(c['documentoPorPagarId']).toBe('d-20');
    expect(c['importe']).toBe(0.3);
    expect(typeof c['operacionId']).toBe('string');
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush(aplicacionSfp('ap-9', 'FP-20', 0.3), { status: 201, statusText: 'Created' });
    await seReleen(m);
  });

  it('un importe con coma no se acepta ni se envía', async () => {
    const m = await conDetalle();
    await abrirAplicar(m, [doc('d-20', 'FP-20', 800)]);
    await capturar(m, '1,5');
    await enviar(m);
    expect(dialogo().textContent).toContain('punto decimal');
    m.ctl.expectNone(APLICAR);
  });

  it('mutación 1: con la respuesta perdida se repite el mismo envío, con la misma clave y el mismo operacionId', async () => {
    const m = await conDetalle();
    await abrirAplicar(m, [doc('d-20', 'FP-20', 800)]);
    await capturar(m, '100');
    await enviar(m);
    const q1 = m.ctl.expectOne(APLICAR);
    q1.error(new ProgressEvent('error'));
    await m.esperar();
    expect(dialogo().querySelector('[data-por-confirmar]')).not.toBeNull();
    expect(campoPorEtiqueta(dialogo(), 'Importe a aplicar')?.disabled).toBe(true);
    boton(dialogo(), 'Reintentar')?.click();
    await m.esperar();
    const q2 = m.ctl.expectOne(APLICAR);
    expect(q2.request.body).toEqual(q1.request.body);
    expect(q2.request.headers.get('Idempotency-Key')).toBe(
      q1.request.headers.get('Idempotency-Key'),
    );
  });

  it('mutación 6: un 422 excede_saldo no cierra ni borra lo capturado; relee los documentos', async () => {
    const m = await conDetalle();
    await abrirAplicar(m, [doc('d-20', 'FP-20', 800)]);
    await capturar(m, '700');
    await enviar(m);
    m.ctl
      .expectOne(APLICAR)
      .flush(
        { codigo: 'fin.por_pagar.excede_saldo', documentoPorPagarId: 'd-20', saldo: 412.37 },
        { status: 422, statusText: 'x' },
      );
    await m.esperar();
    m.ctl.expectOne(DOCS).flush(pagina([doc('d-20', 'FP-20', 412.37)], 200));
    await m.esperar();
    expect(dialogo()).not.toBeNull();
    const e = dialogo().querySelector('[data-error]')?.textContent ?? '';
    expect(e).toContain('ya debe menos');
    expect(e).toContain('$412.37');
    expect(campoPorEtiqueta(dialogo(), 'Importe a aplicar')?.value).toBe('700');
    expect(dialogo().textContent).toContain('FP-20');
  });

  it('un 422 insuficiente se dice, relee el saldo a favor y conserva lo capturado', async () => {
    const m = await conDetalle();
    await abrirAplicar(m, [doc('d-20', 'FP-20', 800)]);
    await capturar(m, '600');
    await enviar(m);
    m.ctl
      .expectOne(APLICAR)
      .flush(
        { codigo: 'fin.saldo_favor_proveedor.insuficiente', saldo: 117.41 },
        { status: 422, statusText: 'x' },
      );
    await m.esperar();
    m.ctl.expectOne(UNO).flush({ ...DETALLE, saldo: 117.41 });
    await m.esperar();
    expect(dialogo().querySelector('[data-error]')?.textContent).toContain('ya no alcanza');
    expect(dialogo().querySelector('[data-saldo-favor]')?.textContent).toContain('$117.41');
    expect(campoPorEtiqueta(dialogo(), 'Importe a aplicar')?.value).toBe('600');
  });

  it('409 ya_registrado: es la misma aplicación; se enseña y se cierra sin reenviar', async () => {
    const m = await conDetalle();
    const avisado = vi.spyOn(TestBed.inject(NotificacionServicio), 'mostrar');
    await abrirAplicar(m, [doc('d-20', 'FP-20', 800)]);
    await capturar(m, '100');
    await enviar(m);
    m.ctl.expectOne(APLICAR).flush(
      {
        codigo: 'fin.saldo_favor_proveedor.ya_registrado',
        aplicacion: aplicacionSfp('ap-9', 'FP-20', 100),
      },
      { status: 409, statusText: 'x' },
    );
    await m.esperar();
    await esperarMs(400);
    expect(document.querySelector('.ui-dialogo')).toBeNull();
    expect(avisado).toHaveBeenCalledWith(expect.stringContaining('ya estaba registrada'));
    expect(avisado).toHaveBeenCalledWith(expect.stringContaining('FP-20'));
    m.ctl.expectNone(APLICAR);
    m.ctl.match(() => true);
  });

  it('revertir: sin motivos configurados lo dice y no deja enviar', async () => {
    const m = await conDetalle();
    await abrirReversa(m, []);
    expect(dialogo().querySelector('[data-sin-motivos]')).not.toBeNull();
    expect(
      (dialogo().querySelector('[data-confirmar-reversa]') as HTMLButtonElement).disabled,
    ).toBe(true);
  });

  it('revertir (mutación 4): cuerpo exacto { operacionId, motivoId } con clave; al terminar se releen', async () => {
    const m = await conDetalle();
    await abrirReversa(m);
    expect(dialogo().textContent).toContain('FP-10');
    expect(dialogo().textContent).toContain('completa');
    (dialogo().querySelector('[data-confirmar-reversa]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl.expectNone(REVERTIR);
    expect(dialogo().textContent).toContain('Elige el motivo');
    await elegirOpcion(m.esperar, dialogo(), 'Motivo de la reversa', 'Motivo de prueba');
    (dialogo().querySelector('[data-confirmar-reversa]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(REVERTIR);
    expect(q.request.method).toBe('POST');
    const c = q.request.body as Record<string, unknown>;
    expect(Object.keys(c).sort()).toEqual(['motivoId', 'operacionId']);
    expect(c['motivoId']).toBe('mo-7');
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush(aplicacionSfp('ap-1', 'FP-10', 300, { estado: 'revertida', reversaId: 'ap-8' }));
    await seReleen(m);
  });

  it('revertir con la respuesta perdida repite el mismo envío; 409 ya_revertido se da por hecho', async () => {
    const m = await conDetalle();
    await abrirReversa(m);
    await elegirOpcion(m.esperar, dialogo(), 'Motivo de la reversa', 'Motivo de prueba');
    (dialogo().querySelector('[data-confirmar-reversa]') as HTMLButtonElement).click();
    await m.esperar();
    const q1 = m.ctl.expectOne(REVERTIR);
    q1.error(new ProgressEvent('error'));
    await m.esperar();
    boton(dialogo(), 'Reintentar')?.click();
    await m.esperar();
    const q2 = m.ctl.expectOne(REVERTIR);
    expect(q2.request.body).toEqual(q1.request.body);
    expect(q2.request.headers.get('Idempotency-Key')).toBe(
      q1.request.headers.get('Idempotency-Key'),
    );
    q2.flush(
      { codigo: 'fin.saldo_favor_proveedor.ya_revertido' },
      { status: 409, statusText: 'x' },
    );
    await m.esperar();
    await esperarMs(400);
    expect(document.querySelector('.ui-dialogo')).toBeNull();
    m.ctl.match(() => true);
  });

  it('axe: la lista, el detalle y aplicar', async () => {
    const m = await conDetalle();
    expect(await violacionesAxe(m.el)).toEqual([]);
    expect(await violacionesAxe(capa())).toEqual([]);
    await abrirAplicar(m, [doc('d-20', 'FP-20', 800)]);
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});
