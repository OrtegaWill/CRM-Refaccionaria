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
} from '../../pruebas/aplicacion';
import { elegirOpcion } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { CLIENTE, FIN, LINEA } from './datos-de-prueba';
import { LineaCredito } from './linea-credito';

const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const esperarMs = (ms: number) => new Promise((r) => setTimeout(r, ms));
const SIN_LINEA = { codigo: 'fin.credito.sin_linea' };

async function montar(p = ['fin.credito.administrar']) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(LineaCredito);
  f.detectChanges();
  await asentar(f);
  const el = f.nativeElement as HTMLElement;
  const esperar = () => asentar(f);
  return { f, ctl, el, esperar };
}

async function elegirCliente(
  m: Awaited<ReturnType<typeof montar>>,
  respuesta: object | 'sin-linea',
) {
  escribir(m.el.querySelector('app-selector-tercero ui-busqueda input'), 'Cliente');
  await esperarMs(400);
  await m.esperar();
  const q = m.ctl.expectOne((r) => r.url === `${API}/ter/terceros`);
  expect(q.request.params.get('rol')).toBe('cliente');
  q.flush(pagina([CLIENTE], 20));
  await m.esperar();
  await elegirOpcion(m.esperar, m.el, 'Cliente', 'Cliente de prueba');
  const g = m.ctl.expectOne(`${FIN}/creditos/t-1`);
  if (respuesta === 'sin-linea') g.flush(SIN_LINEA, { status: 404, statusText: 'x' });
  else g.flush(respuesta);
  await m.esperar();
}

/** Los cierres de quien descarta. */
const esc = () =>
  (capa().querySelector('.cdk-overlay-pane') as HTMLElement).dispatchEvent(
    new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true }),
  );
const alerta = () => capa().querySelector<HTMLElement>('[role="alertdialog"]');
const responder = (texto: string) => boton(alerta() as HTMLElement, texto)?.click();

describe('Crédito de clientes (IT-038; SPEC-FIN-001 §5.1, BR-FIN-001, FR-FIN-001)', () => {
  afterEach(() => limpiar());

  it('sin fin.credito.administrar lo dice y no pide nada', async () => {
    const m = await montar(['fin.abono.registrar']);
    expect(m.el.textContent).toContain('No tienes permiso para administrar el crédito');
    m.ctl.expectNone((r) => r.url.startsWith(`${FIN}/creditos`));
  });

  it('criterio 5: un cliente sin límite asignado no tiene crédito, la pantalla lo dice y no inventa ninguno', async () => {
    const m = await montar();
    await elegirCliente(m, 'sin-linea');
    expect(m.el.querySelector('[data-sin-credito]')?.textContent).toContain(
      'no tiene crédito asignado',
    );
    expect(m.el.querySelector('[data-linea]')).toBeNull();
    expect(m.el.querySelector('[data-asignar]')).not.toBeNull();
  });

  it('criterio 6: muestra límite, plazo, saldo y disponible TAL COMO los manda el servidor, sin recalcularlos', async () => {
    const m = await montar();
    await elegirCliente(m, LINEA);
    expect(m.el.querySelector('[data-limite]')?.textContent).toContain('$1,000.00');
    expect(m.el.querySelector('[data-plazo]')?.textContent).toContain('15 días');
    expect(m.el.querySelector('[data-saldo]')?.textContent).toContain('$300.00');
    // 1000 − 300 sería 700: el servidor dijo 650 y eso es lo que se ve.
    expect(m.el.querySelector('[data-disponible]')?.textContent).toContain('$650.00');
    expect(m.el.textContent).not.toContain('$700.00');
  });

  it('avisa de lo vencido y de un saldo mayor que el límite', async () => {
    const m = await montar();
    await elegirCliente(m, {
      ...LINEA,
      excedido: true,
      saldo: 1200,
      disponible: 0,
      vencido: { bloqueado: true, documentos: 2, importe: 800, diasMaximo: 9 },
    });
    expect(m.el.textContent).toContain('Bloqueado por documentos vencidos');
    expect(m.el.textContent).toContain('Saldo mayor que el límite');
    expect(m.el.querySelector('[data-vencido]')?.textContent).toContain('$800.00');
    expect(m.el.querySelector('[data-vencido]')?.textContent).toContain('9 días');
  });

  it('asignar la primera vez: PUT con límite y plazo, sin version, con Idempotency-Key', async () => {
    const m = await montar();
    await elegirCliente(m, 'sin-linea');
    (m.el.querySelector('[data-asignar]') as HTMLButtonElement).click();
    await m.esperar();
    escribir(campoPorEtiqueta(panel(), 'Límite de crédito'), '2500.50');
    escribir(campoPorEtiqueta(panel(), 'Plazo en días'), '30');
    (panel().querySelector('[data-guardar]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${FIN}/creditos/t-1`);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({ limite: 2500.5, diasPlazo: 30 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ ...LINEA, limite: 2500.5, diasPlazo: 30 });
    await m.esperar();
    m.ctl.expectOne(`${FIN}/creditos/t-1`).flush({ ...LINEA, limite: 2500.5, diasPlazo: 30 });
    await m.esperar();
    expect(m.el.querySelector('[data-limite]')?.textContent).toContain('$2,500.50');
  });

  it('valida el límite y el plazo: «1,5» no es 15, sin signo y plazo entero', async () => {
    const m = await montar();
    await elegirCliente(m, 'sin-linea');
    (m.el.querySelector('[data-asignar]') as HTMLButtonElement).click();
    await m.esperar();
    escribir(campoPorEtiqueta(panel(), 'Límite de crédito'), '1,5');
    escribir(campoPorEtiqueta(panel(), 'Plazo en días'), '7.5');
    (panel().querySelector('[data-guardar]') as HTMLButtonElement).click();
    await m.esperar();
    expect(panel().textContent).toContain('punto decimal');
    expect(panel().textContent).toContain('número entero');
    m.ctl.expectNone(`${FIN}/creditos/t-1`);
    escribir(campoPorEtiqueta(panel(), 'Límite de crédito'), '-5');
    escribir(campoPorEtiqueta(panel(), 'Plazo en días'), '7');
    (panel().querySelector('[data-guardar]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl.expectNone(`${FIN}/creditos/t-1`);
  });

  it('cambiar el límite manda la version; cancelar pide motivo y manda estado y motivo', async () => {
    const m = await montar();
    await elegirCliente(m, LINEA);
    (m.el.querySelector('[data-cambiar]') as HTMLButtonElement).click();
    await m.esperar();
    escribir(campoPorEtiqueta(panel(), 'Límite de crédito'), '800');
    (
      Array.from(panel().querySelectorAll('[role="radio"]')).find((r) =>
        r.textContent?.includes('Cancelada'),
      ) as HTMLElement
    ).click();
    await m.esperar();
    (panel().querySelector('[data-guardar]') as HTMLButtonElement).click();
    await m.esperar();
    expect(panel().textContent).toContain('Escribe el motivo');
    m.ctl.expectNone(`${FIN}/creditos/t-1`);
    escribir(campoPorEtiqueta(panel(), 'Motivo del cambio de estado'), 'cliente en cobranza');
    (panel().querySelector('[data-guardar]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${FIN}/creditos/t-1`);
    expect(q.request.body).toEqual({
      limite: 800,
      diasPlazo: 15,
      estado: 'cancelada',
      motivo: 'cliente en cobranza',
      version: 4,
    });
  });

  it('criterio 4: dos personas cambiando el crédito: el 409 no pisa lo del otro y no se reenvía solo', async () => {
    const m = await montar();
    await elegirCliente(m, LINEA);
    (m.el.querySelector('[data-cambiar]') as HTMLButtonElement).click();
    await m.esperar();
    escribir(campoPorEtiqueta(panel(), 'Límite de crédito'), '900');
    (panel().querySelector('[data-guardar]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl
      .expectOne(`${FIN}/creditos/t-1`)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await m.esperar();
    expect(panel().querySelector('[data-error]')?.textContent).toContain(
      'Otra persona cambió el crédito',
    );
    m.ctl.expectNone(`${FIN}/creditos/t-1`);
  });

  it('respuesta perdida: el mismo envío con la misma clave; nada se edita mientras tanto', async () => {
    const m = await montar();
    await elegirCliente(m, LINEA);
    (m.el.querySelector('[data-cambiar]') as HTMLButtonElement).click();
    await m.esperar();
    escribir(campoPorEtiqueta(panel(), 'Límite de crédito'), '900');
    (panel().querySelector('[data-guardar]') as HTMLButtonElement).click();
    await m.esperar();
    const q1 = m.ctl.expectOne(`${FIN}/creditos/t-1`);
    q1.error(new ProgressEvent('error'));
    await m.esperar();
    expect(panel().querySelector('[data-por-confirmar]')).not.toBeNull();
    expect(campoPorEtiqueta(panel(), 'Límite de crédito')?.disabled).toBe(true);
    boton(panel(), 'Reintentar')?.click();
    await m.esperar();
    const q2 = m.ctl.expectOne(`${FIN}/creditos/t-1`);
    expect(q2.request.body).toEqual(q1.request.body);
    expect(q2.request.headers.get('Idempotency-Key')).toBe(
      q1.request.headers.get('Idempotency-Key'),
    );
  });

  it('un error al leer el crédito se dice como error y se puede reintentar', async () => {
    const m = await montar();
    escribir(m.el.querySelector('app-selector-tercero ui-busqueda input'), 'Cliente');
    await esperarMs(400);
    await m.esperar();
    m.ctl.expectOne((r) => r.url === `${API}/ter/terceros`).flush(pagina([CLIENTE], 20));
    await m.esperar();
    await elegirOpcion(m.esperar, m.el, 'Cliente', 'Cliente de prueba');
    m.ctl.expectOne(`${FIN}/creditos/t-1`).flush({}, { status: 500, statusText: 'x' });
    await m.esperar();
    expect(m.el.querySelector('[data-error]')).not.toBeNull();
    expect(m.el.querySelector('[data-sin-credito]')).toBeNull();
  });

  it('axe: la pantalla y el panel', async () => {
    const m = await montar();
    await elegirCliente(m, LINEA);
    expect(await violacionesAxe(m.el)).toEqual([]);
    (m.el.querySelector('[data-cambiar]') as HTMLButtonElement).click();
    await m.esperar();
    expect(await violacionesAxe(capa())).toEqual([]);
  });

  it('IT-335, F4: cambiar solo el estado cuenta como captura; en vuelo avisa y la ficha se vuelve a leer', async () => {
    const m = await montar();
    await elegirCliente(m, LINEA);
    (m.el.querySelector('[data-cambiar]') as HTMLButtonElement).click();
    await m.esperar();
    (
      Array.from(panel().querySelectorAll('[role="radio"]')).find((r) =>
        r.textContent?.includes('Cancelada'),
      ) as HTMLElement
    ).click();
    await m.esperar();
    esc();
    await m.esperar();
    expect(alerta()?.textContent).toContain('captura sin guardar');
    responder('Cancelar');
    await m.esperar();
    escribir(campoPorEtiqueta(panel(), 'Motivo del cambio de estado'), 'motivo ficticio');
    (panel().querySelector('[data-guardar]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${FIN}/creditos/t-1`);
    esc();
    await m.esperar();
    expect(alerta()?.textContent).toContain('puede haber quedado aplicado');
    responder('Cerrar sin confirmar');
    await m.esperar();
    expect(panel()).toBeNull();
    m.ctl.expectOne(`${FIN}/creditos/t-1`).flush(LINEA);
    await m.esperar();
    // La respuesta que llega tarde vuelve a leer la ficha.
    q.flush({ ...LINEA, estado: 'cancelada' });
    await m.esperar();
    m.ctl.expectOne(`${FIN}/creditos/t-1`).flush({ ...LINEA, estado: 'cancelada' });
    await m.esperar();
    expect(m.el.querySelector('[data-cancelada]')).not.toBeNull();
  });
});
