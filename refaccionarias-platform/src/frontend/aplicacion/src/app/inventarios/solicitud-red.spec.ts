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
import { CONCEPTO_A, INV, elegirOpcion, responderAlmacenes } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { SolicitudesRed } from './solicitud-red';

const SUC_A = { id: 'su-1', nombre: 'Sucursal Ficticia Norte' };
const SUC_B = { id: 'su-2', nombre: 'Sucursal Ficticia Sur' };
const SOLICITUD = {
  id: 'sr-1',
  folio: 'SR-0001',
  direccion: 'enviadas',
  sucursalOrigenId: 'su-1',
  sucursalDestinoId: 'su-propia',
  almacenDestinoId: 'al-1',
  estado: 'solicitada',
  motivo: 'Motivo ficticio',
  rechazoMotivo: null,
  cancelacionMotivo: null,
  solicitadaEn: '2026-12-01T10:00:00-06:00',
  resueltaEn: null,
  lineas: [{ conceptoId: 'c-1', codigo: 'COD-001', nombre: 'Concepto de prueba uno', cantidad: 4 }],
  version: 3,
};
const RECIBIDA = {
  ...SOLICITUD,
  id: 'sr-9',
  folio: 'SR-0009',
  direccion: 'recibidas',
  sucursalOrigenId: 'su-propia',
  sucursalDestinoId: 'su-2',
};

const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const TODOS = [
  'inv.traspaso.solicitar',
  'inv.traspaso.autorizar',
  'inv.existencia.consultar',
  'cat.producto.consultar',
];

async function montar(
  p = TODOS,
  filas: object[] = [SOLICITUD],
  sucursales: object[] = [SUC_A, SUC_B],
) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(SolicitudesRed);
  f.detectChanges();
  ctl.expectOne(`${INV}/sucursales-red`).flush(sucursales);
  const lista = p.some((x) => x.startsWith('inv.traspaso'))
    ? ctl.expectOne((r) => r.url === `${INV}/solicitudes-red`)
    : null;
  lista?.flush(pagina(filas));
  const esperar = () => asentar(f);
  await esperar();
  return { f, ctl, el: f.nativeElement as HTMLElement, esperar, lista };
}

describe('Solicitudes en red (IT-462; SPEC-INV-003 §5.1, US-INV-020)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista las enviadas por omisión con sucursal y estado, y pasa axe', async () => {
    const m = await montar();
    expect(m.lista?.request.params.get('direccion')).toBe('enviadas');
    expect(m.el.textContent).toContain('SR-0001');
    expect(m.el.textContent).toContain('Sucursal Ficticia Norte');
    expect(m.el.textContent).toContain('Solicitada');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('cambiar a recibidas pide direccion=recibidas y muestra quién pide', async () => {
    const m = await montar();
    await elegirOpcion(m.esperar, m.el, 'Tipo', 'Recibidas');
    const q = m.ctl.expectOne((r) => r.url === `${INV}/solicitudes-red`);
    expect(q.request.params.get('direccion')).toBe('recibidas');
    q.flush(pagina([RECIBIDA]));
    await m.esperar();
    expect(m.el.textContent).toContain('SR-0009');
    expect(m.el.textContent).toContain('Sucursal Ficticia Sur');
  });

  it('estado vacío', async () => {
    const v = await montar(TODOS, []);
    expect(v.el.textContent).toContain('No hay solicitudes con ese filtro');
  });

  it('estado de error se dice como error', async () => {
    const ctl = configurar();
    await conSesion(ctl, permisos(...TODOS));
    const f = TestBed.createComponent(SolicitudesRed);
    f.detectChanges();
    ctl.expectOne(`${INV}/sucursales-red`).flush([]);
    ctl
      .expectOne((r) => r.url === `${INV}/solicitudes-red`)
      .flush({ codigo: 'core.error' }, { status: 500, statusText: 'x' });
    await asentar(f);
    expect(f.nativeElement.querySelector('[data-error]')).not.toBeNull();
  });

  it('sin permiso de traspaso no pide la lista y lo dice; sin solicitar no hay botón de alta', async () => {
    const m = await montar(['inv.existencia.consultar']);
    expect(m.el.textContent).toContain('No tienes permiso para ver solicitudes entre sucursales');
  });

  it('sin inv.traspaso.solicitar no hay botón de alta', async () => {
    const s = await montar(['inv.traspaso.autorizar']);
    expect(s.el.querySelector('[data-nuevo]')).toBeNull();
  });

  it('alta: cuerpo exacto con clave de idempotencia y un identificador propio', async () => {
    const m = await montar();
    (m.el.querySelector('[data-nuevo]') as HTMLButtonElement).click();
    await m.esperar();
    responderAlmacenes(m.ctl);
    await m.esperar();
    await elegirOpcion(m.esperar, panel(), 'Pedir a la sucursal', 'Sucursal Ficticia Sur');
    await elegirOpcion(m.esperar, panel(), 'Almacén que recibirá', 'AL1');
    escribir(campoPorEtiqueta(panel(), 'Motivo (opcional)'), 'Reposición ficticia');
    escribir(panel().querySelector('app-selector-concepto ui-busqueda input'), 'COD');
    await new Promise((r) => setTimeout(r, 400));
    await m.esperar();
    m.ctl
      .expectOne(`${API}/cat/conceptos?pagina=1&tamano=20&q=COD`)
      .flush(pagina([CONCEPTO_A], 20));
    await m.esperar();
    await elegirOpcion(
      m.esperar,
      panel().querySelector('app-selector-concepto') as HTMLElement,
      'Producto',
      'COD-001',
    );
    escribir(campoPorEtiqueta(panel(), 'Cantidad'), '2');
    boton(panel(), 'Agregar producto')?.click();
    await m.esperar();
    m.ctl.expectOne(`${API}/cat/conceptos/c-1`).flush(CONCEPTO_A);
    await m.esperar();
    (panel().querySelector('[data-solicitar]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${INV}/solicitudes-red`);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({
      solicitudId: expect.stringMatching(/^[0-9a-f-]{36}$/),
      sucursalOrigenId: 'su-2',
      almacenDestinoId: 'al-1',
      motivo: 'Reposición ficticia',
      lineas: [{ conceptoId: 'c-1', cantidad: 2 }],
    });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    // Respuesta perdida: el reintento sale igual, con la misma clave.
    q.error(new ProgressEvent('error'));
    await m.esperar();
    expect(panel().querySelector('[data-por-confirmar]')).not.toBeNull();
    (panel().querySelector('[data-reintentar]') as HTMLButtonElement).click();
    await m.esperar();
    const r = m.ctl.expectOne(`${INV}/solicitudes-red`);
    expect(r.request.body).toEqual(q.request.body);
    expect(r.request.headers.get('Idempotency-Key')).toBe(q.request.headers.get('Idempotency-Key'));
  });

  it('alta sin otras sucursales dice «No hay otras sucursales» y sin datos no envía', async () => {
    const m = await montar(TODOS, [SOLICITUD], []);
    (m.el.querySelector('[data-nuevo]') as HTMLButtonElement).click();
    await m.esperar();
    responderAlmacenes(m.ctl);
    await m.esperar();
    expect(panel().querySelector('[data-sin-sucursales]')?.textContent).toContain(
      'No hay otras sucursales',
    );
    (panel().querySelector('[data-solicitar]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl.expectNone(`${INV}/solicitudes-red`);
  });

  it('cancelar una enviada: motivo obligatorio, cuerpo exacto y 409 transicion_invalida en español', async () => {
    const m = await montar();
    boton(m.el, 'Ver solicitud SR-0001')?.click();
    await m.esperar();
    responderAlmacenes(m.ctl);
    await m.esperar();
    expect(panel().querySelector('[data-rechazar]')).toBeNull();
    (panel().querySelector('[data-cancelar]') as HTMLButtonElement).click();
    await m.esperar();
    escribir(campoPorEtiqueta(capa(), 'Motivo'), 'ya no hace falta');
    await m.esperar();
    boton(capa(), 'Confirmar cancelación')?.click();
    await m.esperar();
    const q = m.ctl.expectOne(`${INV}/solicitudes-red/sr-1/cancelar`);
    expect(q.request.body).toEqual({ motivo: 'ya no hace falta', version: 3 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ codigo: 'inv.traspaso.transicion_invalida' }, { status: 409, statusText: 'x' });
    await m.esperar();
    expect(panel().querySelector('[data-error]')?.textContent).toContain(
      'no es válida en el estado actual',
    );
  });

  it('rechazar una recibida pide inv.traspaso.autorizar; sin él no aparece', async () => {
    const m = await montar();
    await elegirOpcion(m.esperar, m.el, 'Tipo', 'Recibidas');
    m.ctl.expectOne((r) => r.url === `${INV}/solicitudes-red`).flush(pagina([RECIBIDA]));
    await m.esperar();
    boton(m.el, 'Ver solicitud SR-0009')?.click();
    await m.esperar();
    responderAlmacenes(m.ctl);
    await m.esperar();
    expect(panel().querySelector('[data-cancelar]')).toBeNull();
    (panel().querySelector('[data-rechazar]') as HTMLButtonElement).click();
    await m.esperar();
    escribir(campoPorEtiqueta(capa(), 'Motivo'), 'sin existencia');
    await m.esperar();
    boton(capa(), 'Confirmar rechazo')?.click();
    await m.esperar();
    expect(m.ctl.expectOne(`${INV}/solicitudes-red/sr-9/rechazar`).request.body).toEqual({
      motivo: 'sin existencia',
      version: 3,
    });
  });

  it('con solo inv.traspaso.solicitar la recibida no se rechaza y sí se atiende', async () => {
    const s = await montar(['inv.traspaso.solicitar']);
    await elegirOpcion(s.esperar, s.el, 'Tipo', 'Recibidas');
    s.ctl.expectOne((r) => r.url === `${INV}/solicitudes-red`).flush(pagina([RECIBIDA]));
    await s.esperar();
    boton(s.el, 'Ver solicitud SR-0009')?.click();
    await s.esperar();
    responderAlmacenes(s.ctl);
    await s.esperar();
    expect(panel().querySelector('[data-rechazar]')).toBeNull();
    expect(panel().querySelector('[data-crear-traspaso]')).not.toBeNull();
  });
});
