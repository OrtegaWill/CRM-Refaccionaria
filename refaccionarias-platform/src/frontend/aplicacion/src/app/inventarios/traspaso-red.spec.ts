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
import { TraspasosRed } from './traspaso-red';

const URL = `${INV}/traspasos?pagina=1&tamano=50&destino=sucursal`;
const L1 = {
  id: 'tl-1',
  conceptoId: 'c-1',
  codigo: 'COD-001',
  nombre: 'Concepto de prueba uno',
  cantidadSolicitada: 4,
  cantidadEnviada: 0,
  cantidadRecibida: 0,
  cantidadDanada: 0,
  diferencia: 0,
};
const TRASPASO = {
  id: 'tr-1',
  folio: 'TR-0001',
  almacenOrigenId: 'al-1',
  almacenDestinoId: null,
  sucursalDestinoId: 'su-2',
  solicitudId: null,
  estado: 'solicitado',
  motivo: 'Motivo ficticio',
  solicitadoPor: { id: 'u-1', nombre: 'Usuaria de prueba' },
  autorizadoPor: null,
  enviadoPor: null,
  enviadoEn: null,
  cerradoEn: null,
  ajusteId: null,
  lineas: [L1],
  version: 2,
};
const SUCURSALES = [
  { id: 'su-1', nombre: 'Sucursal Ficticia Norte' },
  { id: 'su-2', nombre: 'Sucursal Ficticia Sur' },
];
const TODOS = [
  'inv.traspaso.solicitar',
  'inv.traspaso.autorizar',
  'inv.existencia.consultar',
  'cat.producto.consultar',
];
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;

async function montar(p = TODOS, filas: object[] = [TRASPASO]) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(TraspasosRed);
  f.detectChanges();
  ctl.expectOne(`${INV}/sucursales-red`).flush(SUCURSALES);
  responderAlmacenes(ctl);
  if (p.some((x) => x.startsWith('inv.traspaso'))) ctl.expectOne(URL).flush(pagina(filas));
  const esperar = () => asentar(f);
  await esperar();
  return { f, ctl, el: f.nativeElement as HTMLElement, esperar };
}

async function abrir(m: Awaited<ReturnType<typeof montar>>, t: object = TRASPASO) {
  boton(m.el, 'Ver traspaso TR-0001')?.click();
  await m.esperar();
  m.ctl.expectOne(`${INV}/traspasos/tr-1`).flush(t);
  await m.esperar();
}

describe('Traspasos a sucursal (IT-462; SPEC-INV-003 §5.1, US-INV-020)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista con el destino «Sucursal …» y pasa axe', async () => {
    const m = await montar();
    expect(m.el.textContent).toContain('Sucursal Sucursal Ficticia Sur');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('estado vacío', async () => {
    const v = await montar(TODOS, []);
    expect(v.el.textContent).toContain('No hay traspasos con ese filtro');
  });

  it('sin permiso lo dice', async () => {
    const s = await montar(['inv.existencia.consultar']);
    expect(s.el.textContent).toContain('No tienes permiso para ver traspasos');
  });

  it('crear desde cero: cuerpo exacto con sucursalDestinoId, líneas y clave de idempotencia', async () => {
    const m = await montar();
    (m.el.querySelector('[data-nuevo]') as HTMLButtonElement).click();
    await m.esperar();
    await elegirOpcion(m.esperar, panel(), 'Almacén de origen', 'AL1');
    await elegirOpcion(m.esperar, panel(), 'Sucursal de destino', 'Sucursal Ficticia Sur');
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
    escribir(campoPorEtiqueta(panel(), 'Cantidad'), '4');
    boton(panel(), 'Agregar producto')?.click();
    await m.esperar();
    m.ctl.expectOne(`${API}/cat/conceptos/c-1`).flush(CONCEPTO_A);
    await m.esperar();
    (panel().querySelector('button[type="submit"]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${INV}/traspasos`);
    expect(q.request.body).toEqual({
      traspasoId: expect.stringMatching(/^[0-9a-f-]{36}$/),
      almacenOrigenId: 'al-1',
      sucursalDestinoId: 'su-2',
      lineas: [{ conceptoId: 'c-1', cantidad: 4 }],
    });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ codigo: 'inv.traspaso.sucursal_no_valida' }, { status: 422, statusText: 'x' });
    await m.esperar();
    expect(panel().textContent).toContain('otra sucursal activa de tu empresa');
  });

  it('sin destino ni líneas no envía y lo dice', async () => {
    const m = await montar();
    (m.el.querySelector('[data-nuevo]') as HTMLButtonElement).click();
    await m.esperar();
    (panel().querySelector('button[type="submit"]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl.expectNone(`${INV}/traspasos`);
    expect(panel().textContent).toContain('Elige la sucursal de destino');
    expect(panel().textContent).toContain('Agrega al menos un producto');
  });

  it('autorizar manda solo la versión y no muestra costos ni recibir/cerrar', async () => {
    const m = await montar();
    await abrir(m);
    expect(panel().textContent).toContain('Sucursal Ficticia Sur');
    expect(panel().textContent).not.toMatch(/costo/i);
    expect(panel().querySelector('[data-recibir], [data-cerrar]')).toBeNull();
    (panel().querySelector('[data-autorizar]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${INV}/traspasos/tr-1/autorizar`);
    expect(q.request.body).toEqual({ version: 2 });
    q.flush({ ...TRASPASO, estado: 'autorizado', version: 3 });
    await m.esperar();
    expect(panel().textContent).toContain('Autorizado');
    expect(panel().querySelector('[data-enviar]')).not.toBeNull();
  });

  it('enviar: cuerpo con versión; 422 cantidad_mayor_disponible y 409 transicion_invalida en español', async () => {
    const m = await montar();
    await abrir(m, { ...TRASPASO, estado: 'autorizado', version: 3 });
    (panel().querySelector('[data-enviar]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${INV}/traspasos/tr-1/enviar`);
    expect(q.request.body).toEqual({ version: 3 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ codigo: 'inv.traspaso.cantidad_mayor_disponible' }, { status: 422, statusText: 'x' });
    await m.esperar();
    expect(panel().querySelector('[data-error]')?.textContent).toContain('mayor que el disponible');
    (panel().querySelector('[data-enviar]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl
      .expectOne(`${INV}/traspasos/tr-1/enviar`)
      .flush({ codigo: 'inv.traspaso.transicion_invalida' }, { status: 409, statusText: 'x' });
    await m.esperar();
    expect(panel().querySelector('[data-error]')?.textContent).toContain(
      'no es válida en el estado actual',
    );
  });

  it('respuesta perdida al enviar: el reintento sale con el mismo cuerpo y la misma clave', async () => {
    const m = await montar();
    await abrir(m, { ...TRASPASO, estado: 'autorizado', version: 3 });
    (panel().querySelector('[data-enviar]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${INV}/traspasos/tr-1/enviar`);
    q.error(new ProgressEvent('error'));
    await m.esperar();
    expect(panel().querySelector('[data-por-confirmar]')).not.toBeNull();
    (panel().querySelector('[data-reintentar]') as HTMLButtonElement).click();
    await m.esperar();
    const r = m.ctl.expectOne(`${INV}/traspasos/tr-1/enviar`);
    expect(r.request.body).toEqual({ version: 3 });
    expect(r.request.headers.get('Idempotency-Key')).toBe(q.request.headers.get('Idempotency-Key'));
  });

  it('permisos: enviar pide solicitar; autorizar y rechazar piden autorizar', async () => {
    const m = await montar(['inv.traspaso.autorizar']);
    await abrir(m, { ...TRASPASO, estado: 'autorizado', version: 3 });
    expect(panel().querySelector('[data-enviar]')).toBeNull();
  });

  it('con solo solicitar no se autoriza ni se rechaza', async () => {
    const s = await montar(['inv.traspaso.solicitar']);
    await abrir(s);
    expect(panel().querySelector('[data-autorizar]')).toBeNull();
    expect(panel().querySelector('[data-rechazar]')).toBeNull();
  });

  it('rechazar pide motivo y manda el cuerpo exacto', async () => {
    const m = await montar();
    await abrir(m);
    (panel().querySelector('[data-rechazar]') as HTMLButtonElement).click();
    await m.esperar();
    escribir(campoPorEtiqueta(capa(), 'Motivo'), 'no procede');
    await m.esperar();
    boton(capa(), 'Rechazar traspaso')?.click();
    await m.esperar();
    expect(m.ctl.expectOne(`${INV}/traspasos/tr-1/rechazar`).request.body).toEqual({
      motivo: 'no procede',
      version: 2,
    });
  });

  it('vista de impresión: muestra la hoja y llama a imprimir', async () => {
    const m = await montar();
    await abrir(m, {
      ...TRASPASO,
      estado: 'enviado',
      enviadoEn: '2026-12-01T10:00:00-06:00',
      lineas: [{ ...L1, cantidadEnviada: 4 }],
    });
    (panel().querySelector('[data-vista]') as HTMLButtonElement).click();
    await m.esperar();
    expect(panel().querySelector('[data-vista-impresion]')).not.toBeNull();
    const imprimir = vi.spyOn(window, 'print').mockImplementation(() => undefined);
    (panel().querySelector('[data-imprimir]') as HTMLButtonElement).click();
    expect(imprimir).toHaveBeenCalledTimes(1);
  });
});
