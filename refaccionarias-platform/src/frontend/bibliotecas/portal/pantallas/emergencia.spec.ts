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
const LISTA = `${P}/emergencias`;
const CRED = `${P}/sucursales/suc-1/credenciales-emergencia`;

const fila = (sucursalId: string, nombre: string, mas: object = {}) => ({
  sucursalId,
  nombre,
  estado: 'normal',
  emergenciaId: null,
  epoca: null,
  abiertaEn: null,
  ultimoLatidoEn: '2026-12-14T10:00:00Z',
  ordenSuspender: null,
  ...mas,
});

const enEmergencia = (mas: object = {}) =>
  fila('suc-2', 'Norte', {
    estado: 'emergencia',
    emergenciaId: 'em-2',
    epoca: 3,
    abiertaEn: '2026-12-14T11:00:00Z',
    ordenSuspender: { estado: 'pendiente', entregadaEn: null },
    ...mas,
  });

const detalle = (mas: object = {}) => ({
  id: 'em-2',
  sucursalId: 'suc-2',
  nombre: 'Norte',
  estado: 'emergencia',
  epoca: 3,
  motivo: 'Motivo ficticio de prueba',
  abiertaPor: 'usr-gerente',
  abiertaEn: '2026-12-14T11:00:00Z',
  ultimoLatidoVisto: null,
  cerradaPor: null,
  cerradaEn: null,
  resultadoVerificacion: null,
  ordenSuspender: { id: 'o-1', estado: 'pendiente', entregadaEn: null },
  pasos: [],
  ...mas,
});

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

const credencial = (usuarioId: string, nombreAcceso: string, mas: object = {}) => ({
  usuarioId,
  nombreAcceso,
  estado: 'activa',
  altaEn: '2026-12-01T15:00:00Z',
  altaPor: 'usr-gerente',
  actualizadaEn: null,
  actualizadaPor: null,
  ...mas,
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
  const harness = await RouterTestingHarness.create('/portal/emergencia');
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
  const escribir = async (texto: string) => {
    const t = raiz().querySelector<HTMLTextAreaElement>('[data-dialogo] textarea')!;
    t.value = texto;
    t.dispatchEvent(new Event('input'));
    await listo();
  };
  const enviar = async () => {
    raiz()
      .querySelector('[data-dialogo] form')!
      .dispatchEvent(new Event('submit', { cancelable: true }));
    await listo();
  };
  const tecla = async (el: Element, key: string, shiftKey = false) => {
    el.dispatchEvent(
      new KeyboardEvent('keydown', { key, shiftKey, bubbles: true, cancelable: true }),
    );
    await listo();
  };
  const aviso = () => raiz().querySelector('[data-aviso]');
  const foco = () => raiz().ownerDocument.activeElement;
  const dialogo = () => raiz().querySelector('[data-dialogo]');
  return {
    ctl,
    raiz,
    listo,
    boton,
    nombrado,
    pulsar,
    escribir,
    enviar,
    tecla,
    aviso,
    foco,
    dialogo,
  };
}

type Montaje = Awaited<ReturnType<typeof montar>>;

async function conLista(filas = [fila('suc-1', 'Centro'), enEmergencia()]): Promise<Montaje> {
  const m = await montar();
  m.ctl.expectOne(LISTA).flush({ elementos: filas });
  await m.listo();
  return m;
}

/** Responde con el 403 de confirmación y repite el segundo factor (o lo cancela). */
async function segundoFactor(m: Montaje, url: string, repetir: boolean) {
  m.ctl
    .expectOne(url)
    .flush({ codigo: 'portal.sesion.confirmar' }, { status: 403, statusText: 'Forbidden' });
  await m.listo();
  const confirmacion = m.raiz().querySelector('[data-confirmacion]')!;
  expect(confirmacion).not.toBeNull();
  if (!repetir) {
    Array.from(confirmacion.querySelectorAll('button'))
      .find((b) => b.textContent?.trim() === 'Cancelar')!
      .click();
    await m.listo();
    return;
  }
  const codigo = confirmacion.querySelector('input')!;
  codigo.value = '123456';
  codigo.dispatchEvent(new Event('input'));
  confirmacion.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
  await m.listo();
  m.ctl.expectOne(`${P}/sesiones/segundo-factor`).flush({ marca: 'marca-tres', venceEn: 'x' });
  await m.listo();
}

async function aCredenciales(m: Montaje, lista = [credencial('usr-1', 'cajero.uno')]) {
  await m.pulsar(
    Array.from(m.raiz().querySelectorAll<HTMLElement>('[role="tab"]')).find((t) =>
      t.textContent?.includes('Credenciales'),
    )!,
  );
  m.ctl.expectOne(`${P}/sucursales`).flush({ elementos: [sucursal('suc-1', 'Centro')] });
  await m.listo();
  const s = m.raiz().querySelector<HTMLSelectElement>('#portal-emergencia-sucursal')!;
  s.value = 'suc-1';
  s.dispatchEvent(new Event('change'));
  await m.listo();
  m.ctl.expectOne(CRED).flush({ elementos: lista });
  await m.listo();
}

describe('Portal: emergencia (IT-679c; SPEC-SYN-005 §5 bis propuesto)', () => {
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  it('lista con encabezados, estado con texto (no solo color), venta, menú y axe', async () => {
    const m = await conLista([
      fila('suc-1', 'Centro'),
      enEmergencia(),
      fila('suc-3', 'Sur', {
        estado: 'conciliando',
        emergenciaId: 'em-3',
        epoca: 2,
        ordenSuspender: { estado: 'ejecutada', entregadaEn: '2026-12-14T12:00:00Z' },
      }),
    ]);
    const encabezados = Array.from(m.raiz().querySelectorAll('th[scope="col"]')).map((t) =>
      t.textContent?.trim(),
    );
    expect(encabezados).toEqual([
      'Sucursal',
      'Estado',
      'Último latido',
      'Época',
      'Abierta',
      'Venta en la sucursal',
      'Acciones',
    ]);
    const filas = m.raiz().querySelectorAll('[data-fila]');
    expect(filas[0]!.textContent).toContain('Normal');
    expect(filas[0]!.textContent).toContain('Sin suspensión');
    expect(filas[1]!.querySelector('ui-insignia')?.textContent).toContain('En emergencia');
    expect(filas[1]!.querySelector('ui-insignia')?.getAttribute('data-tono')).toBe('peligro');
    expect(filas[1]!.textContent).toContain('Suspensión pendiente de que la sucursal se conecte');
    expect(filas[2]!.textContent).toContain('Conciliando');
    expect(filas[2]!.textContent).toContain('Venta suspendida desde');
    expect(m.nombrado('Abrir emergencia en Centro')).not.toBeNull();
    expect(m.nombrado('Abrir emergencia en Norte')).toBeNull();
    expect(m.nombrado('Pedir el cierre de la emergencia de Norte')).not.toBeNull();
    expect(m.nombrado('Pedir el cierre de la emergencia de Sur')).toBeNull();
    expect(m.raiz().querySelector('a[href="/portal/emergencia"]')?.textContent).toContain(
      'Emergencia',
    );
    expect(m.raiz().querySelector('[aria-live="polite"]')).not.toBeNull();
    expect(await violacionesAxe(m.raiz())).toEqual([]);
  });

  it('mutación 4: motivo vacío o de más de 500 no llega a la petición; el error se anuncia', async () => {
    const m = await conLista();
    const abrir = m.nombrado('Abrir emergencia en Centro');
    await m.pulsar(abrir);
    expect(m.dialogo()?.getAttribute('role')).toBe('dialog');
    expect(m.dialogo()?.textContent).toContain('La sucursal dejará de vender en cuanto se conecte');
    expect(m.foco()?.tagName).toBe('TEXTAREA');
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    await m.escribir('   ');
    await m.enviar();
    m.ctl.expectNone(`${P}/sucursales/suc-1/emergencia`);
    expect(m.raiz().querySelector('[data-error-motivo]')?.getAttribute('role')).toBe('alert');
    await m.escribir('x'.repeat(501));
    expect(m.raiz().querySelector('[data-contador]')?.textContent).toContain('501 de 500');
    await m.enviar();
    m.ctl.expectNone(`${P}/sucursales/suc-1/emergencia`);
    expect(m.raiz().querySelector('[data-error-motivo]')?.textContent).toContain('500 caracteres');
  });

  it('mutación 1 y 2: abrir va a la sucursal de la ruta; sin repetir el segundo factor nunca dice «abierta»', async () => {
    const m = await conLista();
    await m.pulsar(m.nombrado('Abrir emergencia en Centro'));
    await m.escribir('  Sin internet ficticio  ');
    await m.enviar();
    const p = m.ctl.expectOne(`${P}/sucursales/suc-1/emergencia`);
    expect(p.request.method).toBe('POST');
    expect(p.request.body).toEqual({ motivo: 'Sin internet ficticio' });
    m.ctl.expectNone((x) => x.url.endsWith('/cerrar'));
    expect(m.raiz().querySelector('[data-confirmacion]')).toBeNull();
    p.flush(
      { id: 'em-9', sucursalId: 'suc-1', estado: 'emergencia', epoca: 1 },
      { status: 201, statusText: 'Created' },
    );
    await m.listo();
    m.ctl.expectOne(LISTA).flush({ elementos: [enEmergencia()] });
    await m.listo();
  });

  it('mutación 1 y 3: segundo factor cancelado: «No se abrió», en alerta con foco, y se relee', async () => {
    const m = await conLista();
    await m.pulsar(m.nombrado('Abrir emergencia en Centro'));
    await m.escribir('Sin internet ficticio');
    await m.enviar();
    await segundoFactor(m, `${P}/sucursales/suc-1/emergencia`, false);
    m.ctl.expectOne(LISTA).flush({ elementos: [fila('suc-1', 'Centro'), enEmergencia()] });
    await m.listo();
    m.ctl.expectNone(`${P}/sucursales/suc-1/emergencia`);
    const a = m.aviso()!;
    expect(a.textContent).toContain('No se abrió la emergencia: no se repitió el segundo factor.');
    expect(a.textContent).not.toContain('Se abrió');
    expect(a.getAttribute('role')).toBe('alert');
    expect(m.foco()).toBe(a);
    expect(m.dialogo()).toBeNull();
  });

  it('mutación 1: con el segundo factor repetido y el 201, «Se abrió» y se relee', async () => {
    const m = await conLista();
    await m.pulsar(m.nombrado('Abrir emergencia en Centro'));
    await m.escribir('Sin internet ficticio');
    await m.enviar();
    await segundoFactor(m, `${P}/sucursales/suc-1/emergencia`, true);
    const repetida = m.ctl.expectOne(`${P}/sucursales/suc-1/emergencia`);
    expect(repetida.request.headers.get('X-Marca-Portal')).toBe('marca-tres');
    repetida.flush(
      { id: 'em-9', sucursalId: 'suc-1', estado: 'emergencia', epoca: 4 },
      { status: 201, statusText: 'Created' },
    );
    await m.listo();
    m.ctl.expectOne(LISTA).flush({ elementos: [enEmergencia()] });
    await m.listo();
    expect(m.aviso()?.textContent).toContain('Se abrió la emergencia en Centro (época 4).');
    expect(m.aviso()?.getAttribute('role')).toBe('status');
  });

  it('mutación 3: 409 «activa», 422 del motivo y 5xx no son éxito; el 5xx dice «No se confirmó» y relee', async () => {
    const m = await conLista();
    await m.pulsar(m.nombrado('Abrir emergencia en Centro'));
    await m.escribir('Motivo uno');
    await m.enviar();
    m.ctl.expectOne(`${P}/sucursales/suc-1/emergencia`).flush(
      {
        codigo: 'syn.datos_invalidos',
        mensaje: 'x',
        detalle: [{ campo: 'motivo', mensaje: 'Es obligatorio, de hasta 500 caracteres.' }],
      },
      { status: 422, statusText: 'x' },
    );
    await m.listo();
    expect(m.dialogo()).not.toBeNull();
    expect(m.raiz().querySelector('[data-error-motivo]')?.textContent).toContain('Es obligatorio');
    expect(m.aviso()).toBeNull();

    await m.enviar();
    m.ctl
      .expectOne(`${P}/sucursales/suc-1/emergencia`)
      .flush(
        { codigo: 'syn.emergencia.activa', mensaje: 'x' },
        { status: 409, statusText: 'Conflict' },
      );
    await m.listo();
    m.ctl.expectOne(LISTA).flush({ elementos: [enEmergencia()] });
    await m.listo();
    expect(m.aviso()?.textContent).toContain('Ya hay una emergencia abierta');
    expect(m.aviso()?.textContent).not.toContain('Se abrió');
    expect(m.foco()).toBe(m.aviso());

    const m2 = m;
    m2.ctl.expectNone(LISTA);
    await m2.pulsar(m2.boton('Actualizar'));
    m2.ctl.expectOne(LISTA).flush({ elementos: [fila('suc-1', 'Centro')] });
    await m2.listo();
    await m2.pulsar(m2.nombrado('Abrir emergencia en Centro'));
    await m2.escribir('Motivo dos');
    await m2.enviar();
    m2.ctl
      .expectOne(`${P}/sucursales/suc-1/emergencia`)
      .flush({ codigo: 'x' }, { status: 503, statusText: 'x' });
    await m2.listo();
    m2.ctl.expectOne(LISTA).flush({ elementos: [fila('suc-1', 'Centro')] });
    await m2.listo();
    expect(m2.aviso()?.textContent).toContain('No se confirmó si se hizo.');
    expect(m2.aviso()?.getAttribute('role')).toBe('alert');
  });

  it('mutación 1, 2 y 5: pedir cierre pide confirmación; «No» y Esc devuelven el foco; Tab queda atrapado', async () => {
    const m = await conLista();
    const cerrar = m.nombrado('Pedir el cierre de la emergencia de Norte');
    await m.pulsar(cerrar);
    m.ctl.expectNone((x) => x.url.endsWith('/cerrar'));
    expect(m.dialogo()?.textContent).toContain('No se puede deshacer');
    expect(m.foco()?.textContent?.trim()).toBe('No pedir cierre');
    await m.tecla(m.foco()!, 'Tab');
    expect(m.foco()?.tagName).toBe('TEXTAREA');
    await m.tecla(m.foco()!, 'Tab', true);
    expect(m.foco()?.textContent?.trim()).toBe('No pedir cierre');
    await m.pulsar(m.boton('No pedir cierre'));
    expect(m.dialogo()).toBeNull();
    expect(m.foco()).toBe(cerrar);

    await m.pulsar(cerrar);
    await m.tecla(m.dialogo()!, 'Escape');
    expect(m.dialogo()).toBeNull();
    expect(m.foco()).toBe(cerrar);
    m.ctl.expectNone((x) => x.url.endsWith('/cerrar'));
  });

  it('mutación 1 y 3: cierre con 409 de transición no es éxito; cancelado no dice «cierre pedido»; con 202 sí', async () => {
    const m = await conLista();
    const cerrar = () => m.nombrado('Pedir el cierre de la emergencia de Norte');
    await m.pulsar(cerrar());
    await m.pulsar(m.boton('Sí, pedir cierre'));
    const p = m.ctl.expectOne(`${P}/emergencias/em-2/cerrar`);
    expect(p.request.method).toBe('POST');
    expect(p.request.body).toEqual({});
    m.ctl.expectNone(`${P}/sucursales/suc-2/emergencia`);
    p.flush(
      { codigo: 'syn.emergencia.transicion_invalida', mensaje: 'x' },
      { status: 409, statusText: 'Conflict' },
    );
    await m.listo();
    m.ctl.expectOne(LISTA).flush({ elementos: [enEmergencia()] });
    await m.listo();
    expect(m.aviso()?.textContent).toContain('no está en un estado que permita');
    expect(m.aviso()?.textContent).not.toContain('Se pidió el cierre');

    await m.pulsar(cerrar());
    await m.pulsar(m.boton('Sí, pedir cierre'));
    await segundoFactor(m, `${P}/emergencias/em-2/cerrar`, false);
    m.ctl.expectOne(LISTA).flush({ elementos: [enEmergencia()] });
    await m.listo();
    expect(m.aviso()?.textContent).toContain(
      'No se pidió el cierre de la emergencia: no se repitió el segundo factor.',
    );

    await m.pulsar(cerrar());
    await m.escribir('Volvió la conexión');
    await m.pulsar(m.boton('Sí, pedir cierre'));
    await segundoFactor(m, `${P}/emergencias/em-2/cerrar`, true);
    const repetida = m.ctl.expectOne(`${P}/emergencias/em-2/cerrar`);
    expect(repetida.request.body).toEqual({ motivo: 'Volvió la conexión' });
    repetida.flush(
      { id: 'em-2', sucursalId: 'suc-2', estado: 'conciliando', cerradaPor: 'u' },
      { status: 202, statusText: 'Accepted' },
    );
    await m.listo();
    m.ctl.expectOne(LISTA).flush({ elementos: [enEmergencia({ estado: 'conciliando' })] });
    await m.listo();
    expect(m.aviso()?.textContent).toContain('Se pidió el cierre de la emergencia de Norte.');
  });

  it('detalle en panel lateral: pasos «aún no disponibles», Esc lo cierra y devuelve el foco', async () => {
    const m = await conLista();
    const ver = m.nombrado('Ver el detalle de la emergencia de Norte');
    await m.pulsar(ver);
    m.ctl.expectOne(`${P}/emergencias/em-2`).flush(detalle());
    await m.listo();
    const panel = m.raiz().querySelector('[data-detalle]')!;
    expect(panel.tagName).toBe('ASIDE');
    expect(panel.textContent).toContain('Motivo ficticio de prueba');
    expect(panel.textContent).toContain('aún no están disponibles');
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    await m.tecla(panel, 'Escape');
    expect(m.raiz().querySelector('[data-detalle]')).toBeNull();
    expect(m.foco()).toBe(ver);
  });

  it('mutación 6: una lectura vieja de la lista no pisa a la última', async () => {
    const m = await conLista();
    await m.pulsar(m.boton('Actualizar'));
    const vieja = m.ctl.expectOne(LISTA);
    await m.pulsar(m.boton('Actualizar'));
    const nueva = m.ctl.expectOne(LISTA);
    nueva.flush({ elementos: [fila('suc-1', 'Centro')] });
    await m.listo();
    vieja.flush({ elementos: [fila('suc-1', 'Centro'), enEmergencia(), fila('suc-9', 'Vieja')] });
    await m.listo();
    expect(m.raiz().querySelectorAll('[data-fila]')).toHaveLength(1);
  });

  it('403 por sección: la lista dice que falta el permiso, no que está vacía', async () => {
    const m = await montar();
    m.ctl
      .expectOne(LISTA)
      .flush(
        { codigo: 'core.permiso.denegado', mensaje: 'x' },
        { status: 403, statusText: 'Forbidden' },
      );
    await m.listo();
    expect(m.raiz().querySelector('[data-error-lista]')?.textContent).toContain(
      'No tienes permiso para ver esta lista.',
    );
    expect(m.raiz().querySelector('[data-sin-filas]')).toBeNull();
  });

  it('mutación 4: con solo la contraseña no abre ni pide nada', async () => {
    const m = await montar('contrasena');
    expect(TestBed.inject(Router).url).toBe('/portal/segundo-factor');
    m.ctl.expectNone(LISTA);
    expect(m.raiz().querySelector('app-portal-emergencia')).toBeNull();
  });

  it('mutación 6: credenciales sin resumen; la baja es DELETE y no pide el segundo factor', async () => {
    const m = await conLista();
    await aCredenciales(m, [
      credencial('usr-1', 'cajero.uno', { resumen: 'RESUMEN-FICTICIO-7781' }),
    ]);
    const filaCred = m.raiz().querySelector('[data-credencial]')!;
    expect(filaCred.textContent).toContain('cajero.uno');
    expect(filaCred.textContent).toContain('Activa');
    expect(m.raiz().textContent).not.toContain('RESUMEN-FICTICIO-7781');
    expect(JSON.stringify(sessionStorage) + JSON.stringify(localStorage)).not.toContain('RESUMEN');
    expect(await violacionesAxe(m.raiz())).toEqual([]);

    await m.pulsar(m.nombrado('Dar de baja la credencial de cajero.uno'));
    const b = m.ctl.expectOne(`${CRED}/usr-1`);
    expect(b.request.method).toBe('DELETE');
    b.flush({ usuarioId: 'usr-1', sucursalId: 'suc-1', estado: 'baja', version: 2 });
    await m.listo();
    m.ctl
      .expectOne(CRED)
      .flush({ elementos: [credencial('usr-1', 'cajero.uno', { estado: 'baja' })] });
    await m.listo();
    expect(m.raiz().querySelector('[data-confirmacion]')).toBeNull();
    expect(m.aviso()?.textContent).toContain('Se dio de baja la credencial de cajero.uno.');
    expect(m.raiz().querySelector('[data-credencial]')?.textContent).toContain('De baja');
  });

  it('mutación 1 y 3: alta con 422 por campo; cancelada no se guarda; la contraseña no queda en pantalla', async () => {
    const m = await conLista();
    await aCredenciales(m);
    await m.pulsar(m.nombrado('Dar de alta o cambiar la credencial de cajero.uno'));
    const clave = () =>
      m.raiz().querySelector<HTMLInputElement>('[data-dialogo] input[type="password"]')!;
    await m.enviar();
    m.ctl.expectNone(`${CRED}/usr-1`);
    expect(m.dialogo()?.textContent).toContain('Escribe la contraseña de emergencia.');
    clave().value = 'corta';
    clave().dispatchEvent(new Event('input'));
    await m.enviar();
    const p = m.ctl.expectOne(`${CRED}/usr-1`);
    expect(p.request.method).toBe('PUT');
    expect(p.request.body).toEqual({ contrasena: 'corta' });
    p.flush(
      {
        codigo: 'core.datos_invalidos',
        mensaje: 'x',
        detalle: [{ campo: 'contrasena', mensaje: 'largo' }],
      },
      { status: 422, statusText: 'x' },
    );
    await m.listo();
    expect(m.dialogo()?.textContent).toContain('no tiene el largo');
    expect(clave().value).toBe('');

    clave().value = 'Larga-y-ficticia-2026';
    clave().dispatchEvent(new Event('input'));
    await m.enviar();
    await segundoFactor(m, `${CRED}/usr-1`, false);
    m.ctl.expectOne(CRED).flush({ elementos: [credencial('usr-1', 'cajero.uno')] });
    await m.listo();
    expect(m.aviso()?.textContent).toContain(
      'No se guardó la credencial: no se repitió el segundo factor.',
    );
    expect(m.dialogo()).toBeNull();
    expect(m.raiz().innerHTML).not.toContain('Larga-y-ficticia-2026');
  });

  it('teclado: las pestañas se cambian con flechas y piden las sucursales una sola vez', async () => {
    const m = await conLista();
    const tabs = () => Array.from(m.raiz().querySelectorAll<HTMLElement>('[role="tab"]'));
    expect(tabs().map((t) => t.getAttribute('aria-selected'))).toEqual(['true', 'false']);
    await m.tecla(tabs()[0]!, 'ArrowRight');
    m.ctl.expectOne(`${P}/sucursales`).flush({ elementos: [sucursal('suc-1', 'Centro')] });
    await m.listo();
    expect(tabs()[1]!.getAttribute('aria-selected')).toBe('true');
    expect(m.foco()).toBe(tabs()[1]);
    expect(m.raiz().querySelector('#portal-emergencia-sucursal')).not.toBeNull();
    await m.tecla(tabs()[1]!, 'Home');
    await m.tecla(tabs()[0]!, 'End');
    m.ctl.expectNone(`${P}/sucursales`);
    expect(await violacionesAxe(m.raiz())).toEqual([]);
  });

  it('alta de otro usuario: pide el identificador y lo pone en la ruta', async () => {
    const m = await conLista();
    await aCredenciales(m, []);
    expect(m.raiz().querySelector('[data-sin-credenciales]')).not.toBeNull();
    await m.pulsar(m.boton('Dar de alta a otro usuario'));
    const [usuario, clave] = Array.from(
      m.raiz().querySelectorAll<HTMLInputElement>('[data-dialogo] input'),
    );
    clave!.value = 'Larga-y-ficticia-2026';
    clave!.dispatchEvent(new Event('input'));
    await m.enviar();
    m.ctl.expectNone((x) => x.url.startsWith(`${CRED}/`));
    expect(m.dialogo()?.textContent).toContain('Escribe el identificador del usuario.');
    usuario!.value = 'a1b2c3d4-0000-4000-8000-000000000077';
    usuario!.dispatchEvent(new Event('input'));
    await m.enviar();
    await segundoFactor(m, `${CRED}/a1b2c3d4-0000-4000-8000-000000000077`, true);
    const r = m.ctl.expectOne(`${CRED}/a1b2c3d4-0000-4000-8000-000000000077`);
    expect(r.request.body).toEqual({ contrasena: 'Larga-y-ficticia-2026' });
    r.flush({
      usuarioId: 'a1b2c3d4-0000-4000-8000-000000000077',
      sucursalId: 'suc-1',
      estado: 'activa',
      version: 1,
    });
    await m.listo();
    m.ctl
      .expectOne(CRED)
      .flush({ elementos: [credencial('a1b2c3d4-0000-4000-8000-000000000077', 'cajero.dos')] });
    await m.listo();
    expect(m.aviso()?.textContent).toContain(
      'Se guardó la credencial de emergencia de cajero.dos.',
    );
  });

  it('alta cuyo usuario no aparece en la lista releída: «Se guardó la credencial de emergencia.», sin «de el»', async () => {
    const m = await conLista();
    await aCredenciales(m, []);
    await m.pulsar(m.boton('Dar de alta a otro usuario'));
    const [usuario, clave] = Array.from(
      m.raiz().querySelectorAll<HTMLInputElement>('[data-dialogo] input'),
    );
    usuario!.value = 'a1b2c3d4-0000-4000-8000-000000000078';
    usuario!.dispatchEvent(new Event('input'));
    clave!.value = 'Larga-y-ficticia-2026';
    clave!.dispatchEvent(new Event('input'));
    await m.enviar();
    await segundoFactor(m, `${CRED}/a1b2c3d4-0000-4000-8000-000000000078`, true);
    m.ctl.expectOne(`${CRED}/a1b2c3d4-0000-4000-8000-000000000078`).flush({
      usuarioId: 'a1b2c3d4-0000-4000-8000-000000000078',
      sucursalId: 'suc-1',
      estado: 'activa',
      version: 1,
    });
    await m.listo();
    m.ctl.expectOne(CRED).flush({ elementos: [] });
    await m.listo();
    expect(m.aviso()?.textContent).toContain('Se guardó la credencial de emergencia.');
    expect(m.aviso()?.textContent).not.toContain('de el ');
  });

  it('IT746_1: un identificador que no es GUID no pide nada y lo dice en su campo', async () => {
    const m = await conLista();
    await aCredenciales(m, []);
    await m.pulsar(m.boton('Dar de alta a otro usuario'));
    const [usuario, clave] = Array.from(
      m.raiz().querySelectorAll<HTMLInputElement>('[data-dialogo] input'),
    );
    usuario!.value = 'juan';
    usuario!.dispatchEvent(new Event('input'));
    clave!.value = 'Larga-y-ficticia-2026';
    clave!.dispatchEvent(new Event('input'));
    await m.enviar();
    m.ctl.expectNone((x) => x.url.startsWith(`${CRED}/`));
    expect(m.dialogo()?.textContent).toContain(
      'El identificador del usuario no tiene el formato correcto.',
    );
  });

  it('IT746_2: un GUID válido en mayúsculas sale en la petición', async () => {
    const m = await conLista();
    await aCredenciales(m, []);
    await m.pulsar(m.boton('Dar de alta a otro usuario'));
    const [usuario, clave] = Array.from(
      m.raiz().querySelectorAll<HTMLInputElement>('[data-dialogo] input'),
    );
    const id = 'A1B2C3D4-0000-4000-8000-0000000000AB';
    usuario!.value = id;
    usuario!.dispatchEvent(new Event('input'));
    clave!.value = 'Larga-y-ficticia-2026';
    clave!.dispatchEvent(new Event('input'));
    await m.enviar();
    const r = m.ctl.expectOne(`${CRED}/${id}`);
    expect(r.request.method).toBe('PUT');
    r.flush({ usuarioId: id, sucursalId: 'suc-1', estado: 'activa', version: 1 });
    await m.listo();
    m.ctl.expectOne(CRED).flush({ elementos: [] });
    await m.listo();
    expect(m.aviso()?.textContent).toContain('Se guardó la credencial de emergencia.');
  });

  it('IT746_3: una respuesta tardía de la sucursal A no pisa las credenciales de la B', async () => {
    const m = await conLista();
    await m.pulsar(
      Array.from(m.raiz().querySelectorAll<HTMLElement>('[role="tab"]')).find((t) =>
        t.textContent?.includes('Credenciales'),
      )!,
    );
    m.ctl
      .expectOne(`${P}/sucursales`)
      .flush({ elementos: [sucursal('suc-1', 'Centro'), sucursal('suc-2', 'Norte')] });
    await m.listo();
    const elegir = async (id: string) => {
      const s = m.raiz().querySelector<HTMLSelectElement>('#portal-emergencia-sucursal')!;
      s.value = id;
      s.dispatchEvent(new Event('change'));
      await m.listo();
    };
    await elegir('suc-1');
    await elegir('suc-2');
    m.ctl
      .expectOne(`${P}/sucursales/suc-2/credenciales-emergencia`)
      .flush({ elementos: [credencial('usr-b', 'cajero.de.norte')] });
    await m.listo();
    m.ctl.expectOne(CRED).flush({ elementos: [credencial('usr-a', 'cajero.de.centro')] });
    await m.listo();
    expect(m.raiz().querySelector('[data-credencial]')?.textContent).toContain('cajero.de.norte');
    expect(m.raiz().textContent).not.toContain('cajero.de.centro');
  });
});
