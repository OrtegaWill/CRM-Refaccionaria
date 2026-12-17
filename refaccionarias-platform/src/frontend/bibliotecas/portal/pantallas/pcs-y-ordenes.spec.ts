import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { interceptorDelPortal } from '../portal.interceptor';
import { rutasDelPortal } from '../portal.rutas';
import { SesionDelPortal } from '../sesion-del-portal';

const P = '/api/v1/portal';
const ORDENES = `${P}/ordenes`;

const sucursal = (id: string, nombre: string) => ({
  id,
  empresaId: 'e-1',
  codigo: 'C-' + id,
  nombre,
  estado: 'activa',
  version: 1,
  zonaHoraria: null,
  zonaEfectiva: 'America/Mexico_City',
});

const pc = (id: string, nombre: string, mas: object = {}) => ({
  id,
  sucursalId: 'suc-1',
  nombre,
  tipo: 'caja-ficticia',
  estado: 'activa',
  activadaEn: '2026-12-01T15:00:00Z',
  ...mas,
});

const orden = (id: string, mas: object = {}) => ({
  id,
  sucursalId: 'suc-1',
  tipo: 'suspenderPc',
  estado: 'pendiente',
  cuerpo: { dispositivoId: 'pc-1' },
  solicitadaPor: 'u-1',
  creadaEn: '2026-12-14T16:00:00Z',
  venceEn: '2026-12-15T16:00:00Z',
  entregadaEn: null,
  resueltaEn: null,
  detalle: null,
  ...mas,
});

const emitida = (tipo: string) => ({
  id: 'o-nueva',
  sucursalId: 'suc-1',
  tipo,
  estado: 'pendiente',
  venceEn: '2026-12-16T16:00:00Z',
});

async function montar(nivel: 'contrasena' | 'completa' = 'completa') {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(withInterceptors([interceptorDelPortal])),
      provideHttpClientTesting(),
      provideRouter([{ path: 'portal', children: rutasDelPortal }]),
    ],
  });
  const sesion = TestBed.inject(SesionDelPortal);
  sesion.entro('marca-uno');
  if (nivel === 'completa') sesion.completo('marca-dos');
  const harness = await RouterTestingHarness.create('/portal/pcs-y-ordenes');
  const ctl = TestBed.inject(HttpTestingController);
  const raiz = (): HTMLElement => harness.fixture.nativeElement;
  const listo = async () => {
    for (let i = 0; i < 4; i++) {
      await new Promise((r) => setTimeout(r));
      harness.fixture.detectChanges();
    }
    await harness.fixture.whenStable();
  };
  await listo();
  const boton = (texto: string) =>
    Array.from(raiz().querySelectorAll('button')).find((b) => b.textContent?.trim() === texto)!;
  const nombrado = (etiqueta: string) =>
    raiz().querySelector<HTMLButtonElement>(`button[aria-label="${etiqueta}"]`)!;
  const pulsar = async (b: HTMLElement) => {
    b.focus();
    b.click();
    await listo();
  };
  const elegir = async (id: string, valor: string) => {
    const s = raiz().querySelector<HTMLSelectElement>(`#${id}`)!;
    s.value = valor;
    s.dispatchEvent(new Event('change'));
    await listo();
  };
  const ordenes = () => ctl.expectOne((p) => p.url === ORDENES);
  const aviso = () => raiz().querySelector('[data-aviso]');
  const foco = () => raiz().ownerDocument.activeElement;
  return { ctl, sesion, raiz, listo, boton, nombrado, pulsar, elegir, ordenes, aviso, foco };
}

type Montaje = Awaited<ReturnType<typeof montar>>;

/** Abre la pantalla con dos sucursales, elige `suc-1` y deja sus PCs y sus órdenes en pantalla. */
async function conSucursal(
  pcs = [pc('pc-1', 'Caja uno'), pc('pc-2', 'Caja dos')],
  lista = [orden('o-1')],
  cajas: object[] = [],
): Promise<Montaje> {
  const m = await montar();
  m.ctl
    .expectOne(`${P}/sucursales`)
    .flush({ elementos: [sucursal('suc-2', 'Norte'), sucursal('suc-1', 'Centro')] });
  m.ordenes().flush({ elementos: [] });
  await m.listo();
  await m.elegir('portal-pcs-sucursal', 'suc-1');
  m.ctl.expectOne(`${P}/sucursales/suc-1/pcs`).flush({ elementos: pcs });
  m.ctl.expectOne(`${P}/sucursales/suc-1/cajas`).flush({ elementos: cajas });
  m.ordenes().flush({ elementos: lista });
  await m.listo();
  return m;
}

/** Relectura tras una acción: PCs y órdenes. */
function releer(
  m: Montaje,
  pcs = [pc('pc-1', 'Caja uno')],
  lista = [orden('o-1')],
  cajas: object[] = [],
) {
  m.ctl.expectOne(`${P}/sucursales/suc-1/pcs`).flush({ elementos: pcs });
  m.ctl.expectOne(`${P}/sucursales/suc-1/cajas`).flush({ elementos: cajas });
  m.ordenes().flush({ elementos: lista });
}

describe('Portal: PCs y órdenes (IT-678; SPEC-SYN-003 §6)', () => {
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  it('tablas con encabezados, nombres de botones, menú y axe', async () => {
    const m = await conSucursal();
    const pcs = m.raiz().querySelectorAll('[data-pc]');
    expect(pcs).toHaveLength(2);
    expect(pcs[0]!.textContent).toContain('Caja uno');
    expect(pcs[0]!.textContent).toContain('Activa');
    const encabezados = Array.from(m.raiz().querySelectorAll('th[scope="col"]')).map((t) =>
      t.textContent?.trim(),
    );
    expect(encabezados).toEqual([
      'Nombre',
      'Tipo',
      'Estado',
      'Caja',
      'Activación',
      'Acciones',
      'Tipo',
      'Sucursal',
      'Estado',
      'Creada',
      'Vence',
      'Entregada',
      'Detalle',
      'Acciones',
    ]);
    const fila = m.raiz().querySelector('[data-orden]')!;
    expect(fila.textContent).toContain('Suspender PC');
    expect(fila.textContent).toContain('Centro');
    expect(fila.textContent).toContain('Pendiente');
    expect(fila.textContent).toContain('Sin entregar');
    expect(m.nombrado('Suspender la PC Caja uno')).not.toBeNull();
    expect(m.nombrado('Revocar la PC Caja dos')).not.toBeNull();
    expect(m.raiz().querySelector('a[href="/portal/pcs-y-ordenes"]')?.textContent).toContain(
      'PCs y órdenes',
    );
    for (const b of Array.from(m.raiz().querySelectorAll('button')))
      expect((b.textContent ?? '').trim() || b.getAttribute('aria-label')).toBeTruthy();
    expect(await violacionesAxe(m.raiz())).toEqual([]);
  });

  it('sin sucursal no pide PCs; sin órdenes ni PCs lo dice', async () => {
    const m = await montar();
    m.ctl.expectOne(`${P}/sucursales`).flush({ elementos: [sucursal('suc-1', 'Centro')] });
    m.ordenes().flush({ elementos: [] });
    await m.listo();
    m.ctl.expectNone((p) => p.url.endsWith('/pcs'));
    expect(m.raiz().querySelector('[data-sin-sucursal]')).not.toBeNull();
    expect(m.raiz().querySelector('[data-sin-ordenes]')).not.toBeNull();
    await m.elegir('portal-pcs-sucursal', 'suc-1');
    m.ctl.expectOne(`${P}/sucursales/suc-1/pcs`).flush({ elementos: [] });
    m.ctl.expectOne(`${P}/sucursales/suc-1/cajas`).flush({ elementos: [] });
    m.ordenes().flush({ elementos: [] });
    await m.listo();
    expect(m.raiz().querySelector('[data-sin-pcs]')).not.toBeNull();
  });

  it('mutación 1: suspender no pide confirmación ni segundo factor; avisa pendiente y relee', async () => {
    const m = await conSucursal();
    await m.pulsar(m.nombrado('Suspender la PC Caja uno'));
    expect(m.raiz().querySelector('[data-confirmar-revocar]')).toBeNull();
    const p = m.ctl.expectOne(`${P}/pcs/pc-1/suspender`);
    expect(p.request.method).toBe('POST');
    expect(p.request.body).toEqual({});
    m.ctl.expectNone(`${P}/pcs/pc-1/revocar`);
    p.flush(emitida('suspenderPc'), { status: 202, statusText: 'Accepted' });
    await m.listo();
    releer(m, [pc('pc-1', 'Caja uno')], [orden('o-1'), orden('o-nueva')]);
    await m.listo();
    expect(m.raiz().querySelector('[data-confirmacion]')).toBeNull();
    expect(m.aviso()?.textContent).toContain('Se ordenó suspender la PC Caja uno.');
    expect(m.aviso()?.textContent).toContain('pendiente de que la sucursal se conecte');
    expect(m.raiz().querySelectorAll('[data-orden]')).toHaveLength(2);
    expect(m.foco()).toBe(m.aviso());
  });

  it('mutación 1 y 2: revocar pide confirmar en pantalla, luego el segundo factor, y va a su ruta', async () => {
    const m = await conSucursal();
    const revocar = m.nombrado('Revocar la PC Caja uno');
    await m.pulsar(revocar);
    m.ctl.expectNone((p) => p.url.startsWith(`${P}/pcs/`));
    expect(m.raiz().querySelector('[data-confirmar-revocar]')).not.toBeNull();
    expect(m.foco()?.textContent?.trim()).toBe('No revocar');
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    await m.pulsar(m.boton('No revocar'));
    m.ctl.expectNone((p) => p.url.startsWith(`${P}/pcs/`));
    expect(m.foco()).toBe(revocar);

    await m.pulsar(revocar);
    await m.pulsar(m.boton('Sí, revocar'));
    m.ctl.expectNone(`${P}/pcs/pc-1/suspender`);
    m.ctl
      .expectOne(`${P}/pcs/pc-1/revocar`)
      .flush({ codigo: 'portal.sesion.confirmar' }, { status: 403, statusText: 'Forbidden' });
    await m.listo();
    const dialogo = m.raiz().querySelector('[data-confirmacion]')!;
    expect(dialogo).not.toBeNull();
    const codigo = dialogo.querySelector('input')!;
    codigo.value = '123456';
    codigo.dispatchEvent(new Event('input'));
    dialogo.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await m.listo();
    m.ctl.expectOne(`${P}/sesiones/segundo-factor`).flush({ marca: 'marca-tres', venceEn: 'x' });
    await m.listo();
    const repetida = m.ctl.expectOne(`${P}/pcs/pc-1/revocar`);
    expect(repetida.request.headers.get('X-Marca-Portal')).toBe('marca-tres');
    repetida.flush(emitida('revocarPc'), { status: 202, statusText: 'Accepted' });
    await m.listo();
    releer(m);
    await m.listo();
    expect(m.aviso()?.textContent).toContain('Se ordenó revocar la PC Caja uno.');
  });

  it('mutación 1: si no se repite el segundo factor, «no se revocó» y no se reintenta', async () => {
    const m = await conSucursal();
    await m.pulsar(m.nombrado('Revocar la PC Caja dos'));
    await m.pulsar(m.boton('Sí, revocar'));
    m.ctl
      .expectOne(`${P}/pcs/pc-2/revocar`)
      .flush({ codigo: 'portal.sesion.confirmar' }, { status: 403, statusText: 'Forbidden' });
    await m.listo();
    m.boton('Cancelar').click();
    await m.listo();
    releer(m);
    await m.listo();
    m.ctl.expectNone(`${P}/pcs/pc-2/revocar`);
    const texto = m.aviso()?.textContent ?? '';
    expect(texto).toContain('No se revocó la PC: no se repitió el segundo factor.');
    expect(texto).not.toContain('Se ordenó');
    expect(m.aviso()?.getAttribute('role')).toBe('alert');
  });

  it('mutación 2 y 3: cancelar es DELETE; el 409 se dice como rechazo, con foco y relectura', async () => {
    const m = await conSucursal();
    await m.pulsar(m.boton('Cancelar'));
    const c = m.ctl.expectOne(`${ORDENES}/o-1`);
    expect(c.request.method).toBe('DELETE');
    c.flush(
      { codigo: 'syn.orden.transicion_invalida', mensaje: 'x' },
      { status: 409, statusText: 'Conflict' },
    );
    await m.listo();
    m.ordenes().flush({ elementos: [orden('o-1', { estado: 'ejecutada' })] });
    await m.listo();
    const a = m.aviso()!;
    expect(a.textContent).toContain('Esa orden ya no se puede cancelar');
    expect(a.textContent).not.toContain('Se canceló');
    expect(a.getAttribute('role')).toBe('alert');
    expect(m.foco()).toBe(a);
    expect(m.raiz().querySelector('[data-orden]')?.textContent).toContain('Ejecutada');

    await m.pulsar(m.boton('Cancelar'));
    m.ctl.expectOne(`${ORDENES}/o-1`).flush(orden('o-1', { estado: 'cancelada' }));
    await m.listo();
    m.ordenes().flush({ elementos: [orden('o-1', { estado: 'cancelada' })] });
    await m.listo();
    expect(m.aviso()?.textContent).toContain('Se canceló la orden Suspender PC.');
  });

  it('mutación 3 y 5: un 404 o una respuesta perdida al suspender no son éxito; el foco va al aviso', async () => {
    const m = await conSucursal();
    await m.pulsar(m.nombrado('Suspender la PC Caja dos'));
    m.ctl
      .expectOne(`${P}/pcs/pc-2/suspender`)
      .flush({ codigo: 'core.no_existe', mensaje: 'x' }, { status: 404, statusText: 'Not Found' });
    await m.listo();
    releer(m);
    await m.listo();
    expect(m.aviso()?.textContent).toContain('Ya no existe o no está a tu alcance.');
    expect(m.foco()).toBe(m.aviso());

    await m.pulsar(m.nombrado('Suspender la PC Caja uno'));
    m.ctl.expectOne(`${P}/pcs/pc-1/suspender`).error(new ProgressEvent('error'));
    await m.listo();
    releer(m);
    await m.listo();
    const texto = m.aviso()?.textContent ?? '';
    expect(texto).toContain('No hay conexión con el portal.');
    expect(texto).toContain('No se confirmó si se hizo.');
    expect(m.foco()).toBe(m.aviso());
  });

  it('D2: un 403 se muestra por sección, no como lista vacía', async () => {
    const m = await montar();
    m.ctl.expectOne(`${P}/sucursales`).flush({ elementos: [sucursal('suc-1', 'Centro')] });
    m.ordenes().flush(
      { codigo: 'core.permiso.denegado', mensaje: 'x' },
      { status: 403, statusText: 'Forbidden' },
    );
    await m.listo();
    expect(m.raiz().querySelector('[data-error-ordenes]')?.textContent).toContain(
      'No tienes permiso para ver esta lista.',
    );
    expect(m.raiz().querySelector('[data-sin-ordenes]')).toBeNull();
    await m.elegir('portal-pcs-sucursal', 'suc-1');
    m.ctl
      .expectOne(`${P}/sucursales/suc-1/pcs`)
      .flush(
        { codigo: 'core.permiso.denegado', mensaje: 'x' },
        { status: 403, statusText: 'Forbidden' },
      );
    m.ctl.expectOne(`${P}/sucursales/suc-1/cajas`).flush({ elementos: [] });
    m.ordenes().flush({ elementos: [orden('o-1')] });
    await m.listo();
    expect(m.raiz().querySelector('[data-error-pcs]')?.textContent).toContain(
      'No tienes permiso para ver esta lista.',
    );
    expect(m.raiz().querySelector('[data-sin-pcs]')).toBeNull();
    expect(m.raiz().querySelectorAll('[data-orden]')).toHaveLength(1);
    expect(m.raiz().querySelector('[data-error-pcs]')?.getAttribute('role')).toBe('alert');
  });

  it('mutación 4: los filtros de sucursal y estado llegan a la petición y manda la última respuesta', async () => {
    const m = await montar();
    m.ctl
      .expectOne(`${P}/sucursales`)
      .flush({ elementos: [sucursal('suc-1', 'Centro'), sucursal('suc-2', 'Norte')] });
    const inicial = m.ordenes();
    expect(inicial.request.params.keys()).toEqual([]);
    inicial.flush({ elementos: [] });
    await m.listo();
    await m.elegir('portal-pcs-sucursal', 'suc-2');
    m.ctl.expectOne(`${P}/sucursales/suc-2/pcs`).flush({ elementos: [] });
    m.ctl.expectOne(`${P}/sucursales/suc-2/cajas`).flush({ elementos: [] });
    const porSucursal = m.ordenes();
    expect(porSucursal.request.params.get('sucursalId')).toBe('suc-2');
    porSucursal.flush({ elementos: [] });
    await m.listo();

    await m.elegir('portal-ordenes-estado', 'pendiente');
    const vieja = m.ordenes();
    expect(vieja.request.params.get('estado')).toBe('pendiente');
    expect(vieja.request.params.get('sucursalId')).toBe('suc-2');
    await m.elegir('portal-ordenes-estado', 'vencida');
    const nueva = m.ordenes();
    expect(nueva.request.params.get('estado')).toBe('vencida');
    nueva.flush({ elementos: [orden('o-v', { sucursalId: 'suc-2', estado: 'vencida' })] });
    await m.listo();
    vieja.flush({ elementos: [orden('o-p', { sucursalId: 'suc-2' }), orden('o-q')] });
    await m.listo();
    const filas = m.raiz().querySelectorAll('[data-orden]');
    expect(filas).toHaveLength(1);
    expect(filas[0]!.textContent).toContain('Vencida');
    expect(filas[0]!.textContent).toContain('Norte');
  });

  it('mutación 4: con solo la contraseña no abre ni pide nada', async () => {
    const m = await montar('contrasena');
    expect(TestBed.inject(Router).url).toBe('/portal/segundo-factor');
    m.ctl.expectNone((p) => p.url.startsWith(ORDENES) || p.url.endsWith('/sucursales'));
    expect(m.raiz().querySelector('#portal-pcs-sucursal')).toBeNull();
  });

  it('teclado: Escape en la confirmación no revoca y devuelve el foco', async () => {
    const m = await conSucursal();
    const revocar = m.nombrado('Revocar la PC Caja uno');
    await m.pulsar(revocar);
    m.raiz()
      .querySelector('[data-confirmar-revocar]')!
      .dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await m.listo();
    expect(m.raiz().querySelector('[data-confirmar-revocar]')).toBeNull();
    m.ctl.expectNone((p) => p.url.startsWith(`${P}/pcs/`));
    expect(m.foco()).toBe(revocar);
  });
  it('IT-698: «Historial» por fila abre el panel de esa PC, sin ruta hija, y al cerrar el foco vuelve a la fila', async () => {
    const m = await conSucursal();
    const boton = m.nombrado('Historial de la PC Caja dos');
    expect(boton).not.toBeNull();
    await m.pulsar(boton);
    const p = m.ctl.expectOne((r) => r.url === `${P}/pcs/pc-2/historial`);
    expect(p.request.params.get('tamano')).toBe('50');
    p.flush({ elementos: [], siguiente: null });
    await m.listo();
    expect(m.raiz().querySelector('[data-historial]')!.textContent).toContain('Caja dos');
    expect(TestBed.inject(Router).url).toBe('/portal/pcs-y-ordenes');
    (m.raiz().querySelector('[data-cerrar-historial]') as HTMLElement).click();
    await m.listo();
    expect(m.raiz().querySelector('[data-historial]')).toBeNull();
    expect(m.foco()).toBe(boton);
  });
});
