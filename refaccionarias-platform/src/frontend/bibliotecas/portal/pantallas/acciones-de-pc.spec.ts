import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { interceptorDelPortal } from '../portal.interceptor';
import { rutasDelPortal } from '../portal.rutas';
import { SesionDelPortal } from '../sesion-del-portal';

const P = '/api/v1/portal';
const PCS = `${P}/sucursales/suc-1/pcs`;
const CAJAS = `${P}/sucursales/suc-1/cajas`;

const pc = (id: string, nombre: string, estado: string) => ({
  id,
  sucursalId: 'suc-1',
  nombre,
  tipo: 'caja-ficticia',
  estado,
  activadaEn: '2026-12-01T15:00:00Z',
});

const caja = (id: string, nombre: string, mas: object = {}) => ({
  id,
  clave: 'CJ-' + id,
  nombre,
  dispositivoId: null,
  activa: true,
  turnoAbierto: false,
  ...mas,
});

const emitida = (tipo: string) => ({
  id: 'o-nueva',
  sucursalId: 'suc-1',
  tipo,
  estado: 'pendiente',
  venceEn: '2026-12-16T16:00:00Z',
});

const TODAS = [
  pc('pc-a', 'Caja activa', 'activa'),
  pc('pc-s', 'Caja suspendida', 'suspendida'),
  pc('pc-p', 'Caja pendiente', 'pendiente'),
  pc('pc-r', 'Caja revocada', 'revocada'),
];

async function montar(pcs: object[], cajas: object[]) {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(withInterceptors([interceptorDelPortal])),
      provideHttpClientTesting(),
      provideRouter([{ path: 'portal', children: rutasDelPortal }]),
    ],
  });
  const sesion = TestBed.inject(SesionDelPortal);
  sesion.entro('marca-uno');
  sesion.completo('marca-dos');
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
  const esAltas = (p: {
    url: string;
    params: { get(k: string): string | null; has(k: string): boolean };
  }) =>
    p.url === `${P}/ordenes` &&
    p.params.get('estado') === 'pendiente' &&
    p.params.has('sucursalId');
  const ordenes = () => ctl.expectOne((p) => p.url === `${P}/ordenes` && !esAltas(p));
  const altas = () => ctl.expectOne(esAltas).flush({ elementos: [] });
  const pulsar = async (b: HTMLElement) => {
    b.focus();
    b.click();
    await listo();
  };
  const nombrado = (etiqueta: string) =>
    raiz().querySelector<HTMLButtonElement>(`button[aria-label="${etiqueta}"]`);
  const boton = (texto: string) =>
    Array.from(raiz().querySelectorAll('button')).find((b) => b.textContent?.trim() === texto)!;
  const releer = (nuevas = pcs, nuevasCajas = cajas) => {
    ctl.expectOne(PCS).flush({ elementos: nuevas });
    ctl.expectOne(CAJAS).flush({ elementos: nuevasCajas });
    altas();
    ordenes().flush({ elementos: [] });
  };

  ctl.expectOne(`${P}/sucursales`).flush({
    elementos: [
      {
        id: 'suc-1',
        empresaId: 'e-1',
        codigo: 'C1',
        nombre: 'Centro',
        estado: 'activa',
        version: 1,
        zonaHoraria: null,
        zonaEfectiva: 'America/Mexico_City',
      },
    ],
  });
  ordenes().flush({ elementos: [] });
  await listo();
  const s = raiz().querySelector<HTMLSelectElement>('#portal-pcs-sucursal')!;
  s.value = 'suc-1';
  s.dispatchEvent(new Event('change'));
  await listo();
  ctl.expectOne(PCS).flush({ elementos: pcs });
  ctl.expectOne(CAJAS).flush({ elementos: cajas });
  altas();
  ordenes().flush({ elementos: [] });
  await listo();
  return {
    ctl,
    raiz,
    listo,
    pulsar,
    nombrado,
    boton,
    releer,
    aviso: () => raiz().querySelector('[data-aviso]'),
    foco: () => raiz().ownerDocument.activeElement,
    dialogo: () => raiz().querySelector<HTMLElement>('[data-dialogo]'),
    escribir: async (valor: string) => {
      const i = raiz().querySelector<HTMLInputElement>('[data-nombre]')!;
      i.value = valor;
      i.dispatchEvent(new Event('input'));
      await listo();
    },
    enviar: async () => {
      raiz()
        .querySelector('[data-dialogo] form')!
        .dispatchEvent(new Event('submit', { cancelable: true }));
      await listo();
    },
    tecla: async (key: string, shiftKey = false) => {
      (raiz().ownerDocument.activeElement ?? raiz()).dispatchEvent(
        new KeyboardEvent('keydown', { key, shiftKey, bubbles: true }),
      );
      await listo();
    },
  };
}

describe('Portal: acciones de una PC, F1 (IT-696; SPEC-SYN-003 §6)', () => {
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  it('mutación 8: cada acción solo en su estado; la columna Caja sale de las cajas', async () => {
    const m = await montar(TODAS, [caja('cj-1', 'Mostrador 1', { dispositivoId: 'pc-a' })]);
    expect(m.nombrado('Renombrar la PC Caja activa')).not.toBeNull();
    expect(m.nombrado('Asignar caja a la PC Caja activa')).not.toBeNull();
    expect(m.nombrado('Reactivar la PC Caja activa')).toBeNull();
    expect(m.nombrado('Reactivar la PC Caja suspendida')).not.toBeNull();
    expect(m.nombrado('Renombrar la PC Caja suspendida')).not.toBeNull();
    expect(m.nombrado('Asignar caja a la PC Caja suspendida')).toBeNull();
    expect(m.nombrado('Renombrar la PC Caja pendiente')).not.toBeNull();
    expect(m.nombrado('Reactivar la PC Caja pendiente')).toBeNull();
    expect(m.nombrado('Renombrar la PC Caja revocada')).toBeNull();
    expect(m.nombrado('Reactivar la PC Caja revocada')).toBeNull();
    expect(m.nombrado('Asignar caja a la PC Caja revocada')).toBeNull();
    const filas = m.raiz().querySelectorAll('[data-pc]');
    expect(filas[0]!.querySelector('[data-caja]')!.textContent).toContain('Mostrador 1');
    expect(filas[1]!.querySelector('[data-caja]')!.textContent).toContain('Sin caja');
    expect(filas[1]!.querySelector('ui-insignia')!.textContent).toContain('Suspendida');
    expect(await violacionesAxe(m.raiz())).toEqual([]);
  });

  it('mutación 3: nombre vacío o de 101 no llega a la petición; error en su campo', async () => {
    const m = await montar(TODAS, []);
    const abrir = m.nombrado('Renombrar la PC Caja activa')!;
    await m.pulsar(abrir);
    expect(m.foco()).toBe(m.raiz().querySelector('[data-nombre]'));
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    await m.escribir('   ');
    await m.enviar();
    m.ctl.expectNone((p) => p.url.startsWith(`${P}/pcs/`));
    const error = m.raiz().querySelector('[data-error-nombre]')!;
    expect(error.textContent).toContain('1 a 100 caracteres');
    expect(error.getAttribute('role')).toBe('alert');
    expect(m.raiz().querySelector('[data-nombre]')!.getAttribute('aria-invalid')).toBe('true');
    expect(m.foco()).toBe(m.raiz().querySelector('[data-nombre]'));
    await m.escribir('x'.repeat(101));
    await m.enviar();
    m.ctl.expectNone((p) => p.url.startsWith(`${P}/pcs/`));
    expect(m.raiz().querySelector('[data-error-nombre]')).not.toBeNull();
    await m.escribir('x'.repeat(100));
    await m.enviar();
    const p = m.ctl.expectOne(`${P}/pcs/pc-a/renombrar`);
    expect(p.request.body).toEqual({ nombre: 'x'.repeat(100) });
    p.flush(emitida('renombrarPc'), { status: 202, statusText: 'Accepted' });
    await m.listo();
    m.releer();
    await m.listo();
  });

  it('renombrar: cuerpo exacto, 202 pendiente con aviso con foco y relectura', async () => {
    const m = await montar(TODAS, []);
    await m.pulsar(m.nombrado('Renombrar la PC Caja activa')!);
    await m.escribir('  Mostrador ficticio ');
    await m.enviar();
    const p = m.ctl.expectOne(`${P}/pcs/pc-a/renombrar`);
    expect(p.request.method).toBe('POST');
    expect(p.request.body).toEqual({ nombre: 'Mostrador ficticio' });
    p.flush(emitida('renombrarPc'), { status: 202, statusText: 'Accepted' });
    await m.listo();
    m.releer([pc('pc-a', 'Caja activa', 'activa')]);
    await m.listo();
    expect(m.dialogo()).toBeNull();
    expect(m.aviso()?.textContent).toContain('Queda pendiente de que la sucursal se conecte.');
    expect(m.foco()).toBe(m.aviso());
  });

  it('mutación 7: el 422 se decide por su código; el campo nombre queda en el diálogo', async () => {
    const m = await montar(TODAS, []);
    await m.pulsar(m.nombrado('Renombrar la PC Caja activa')!);
    await m.escribir('Repetida');
    await m.enviar();
    m.ctl
      .expectOne(`${P}/pcs/pc-a/renombrar`)
      .flush(
        { codigo: 'syn.dispositivo.nombre_repetido', mensaje: 'x' },
        { status: 422, statusText: 'Unprocessable' },
      );
    await m.listo();
    expect(m.dialogo()).not.toBeNull();
    expect(m.raiz().querySelector('[data-error-nombre]')!.textContent).toContain(
      'Ya hay otra PC con ese nombre',
    );
    await m.enviar();
    m.ctl.expectOne(`${P}/pcs/pc-a/renombrar`).flush(
      {
        codigo: 'syn.datos_invalidos',
        mensaje: 'x',
        detalle: [{ campo: 'nombre', mensaje: 'Nombre inválido ficticio.' }],
      },
      { status: 422, statusText: 'Unprocessable' },
    );
    await m.listo();
    expect(m.raiz().querySelector('[data-error-nombre]')!.textContent).toContain(
      'Nombre inválido ficticio.',
    );
    expect(m.aviso()).toBeNull();
  });

  it('mutación 2: reactivar pide confirmación; ninguna petición antes de «Sí»', async () => {
    const m = await montar(TODAS, []);
    const abrir = m.nombrado('Reactivar la PC Caja suspendida')!;
    await m.pulsar(abrir);
    m.ctl.expectNone((p) => p.url.startsWith(`${P}/pcs/`));
    expect(m.dialogo()!.getAttribute('role')).toBe('alertdialog');
    expect(m.foco()?.textContent?.trim()).toBe('No reactivar');
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    await m.pulsar(m.boton('No reactivar'));
    m.ctl.expectNone((p) => p.url.startsWith(`${P}/pcs/`));
    expect(m.dialogo()).toBeNull();
    expect(m.foco()).toBe(abrir);
  });

  it('mutación 1: reactivar repite el segundo factor y solo entonces es pendiente', async () => {
    const m = await montar(TODAS, []);
    await m.pulsar(m.nombrado('Reactivar la PC Caja suspendida')!);
    await m.pulsar(m.boton('Sí, reactivar'));
    const primera = m.ctl.expectOne(`${P}/pcs/pc-s/reactivar`);
    expect(primera.request.body).toEqual({});
    primera.flush({ codigo: 'portal.sesion.confirmar' }, { status: 403, statusText: 'Forbidden' });
    await m.listo();
    expect(m.aviso()).toBeNull();
    const confirmacion = m.raiz().querySelector('[data-confirmacion]')!;
    const codigo = confirmacion.querySelector('input')!;
    codigo.value = '123456';
    codigo.dispatchEvent(new Event('input'));
    confirmacion.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await m.listo();
    m.ctl.expectOne(`${P}/sesiones/segundo-factor`).flush({ marca: 'marca-tres', venceEn: 'x' });
    await m.listo();
    const repetida = m.ctl.expectOne(`${P}/pcs/pc-s/reactivar`);
    expect(repetida.request.headers.get('X-Marca-Portal')).toBe('marca-tres');
    repetida.flush(emitida('reactivarPc'), { status: 202, statusText: 'Accepted' });
    await m.listo();
    m.releer();
    await m.listo();
    expect(m.aviso()?.textContent).toContain('Se ordenó reactivar la PC Caja suspendida.');
    expect(m.aviso()?.textContent).toContain('Queda pendiente de que la sucursal se conecte.');
  });

  it('mutación 1: si se cancela el segundo factor, «No se reactivó la PC» y nada más', async () => {
    const m = await montar(TODAS, []);
    await m.pulsar(m.nombrado('Reactivar la PC Caja suspendida')!);
    await m.pulsar(m.boton('Sí, reactivar'));
    m.ctl
      .expectOne(`${P}/pcs/pc-s/reactivar`)
      .flush({ codigo: 'portal.sesion.confirmar' }, { status: 403, statusText: 'Forbidden' });
    await m.listo();
    m.boton('Cancelar').click();
    await m.listo();
    m.releer();
    await m.listo();
    m.ctl.expectNone(`${P}/pcs/pc-s/reactivar`);
    const texto = m.aviso()?.textContent ?? '';
    expect(texto).toContain('No se reactivó la PC: no se repitió el segundo factor.');
    expect(texto).not.toContain('Se ordenó');
    expect(m.aviso()?.getAttribute('role')).toBe('alert');
  });

  it('mutación 4: solo se ofrecen cajas activas, sin turno y libres; «Sin caja» siempre', async () => {
    const m = await montar(TODAS, [
      caja('cj-libre', 'Libre'),
      caja('cj-propia', 'Propia', { dispositivoId: 'pc-a' }),
      caja('cj-ocupada', 'Ocupada', { dispositivoId: 'pc-otra' }),
      caja('cj-turno', 'Con turno', { turnoAbierto: true }),
      caja('cj-baja', 'Inactiva', { activa: false }),
    ]);
    await m.pulsar(m.nombrado('Asignar caja a la PC Caja activa')!);
    const ofrecidas = Array.from(m.raiz().querySelectorAll('[data-caja]'))
      .filter((e) => e.tagName === 'INPUT')
      .map((e) => e.getAttribute('data-caja'));
    expect(ofrecidas).toEqual(['sin-caja', 'cj-libre', 'cj-propia']);
    expect(m.raiz().querySelector<HTMLInputElement>('[data-caja="cj-propia"]')!.checked).toBe(true);
    expect(await violacionesAxe(m.raiz())).toEqual([]);
  });

  it('mutación 5: «Sin caja» manda cajaId null, no lo omite; una caja manda su id', async () => {
    const m = await montar(TODAS, [
      caja('cj-libre', 'Libre'),
      caja('cj-propia', 'Propia', { dispositivoId: 'pc-a' }),
    ]);
    await m.pulsar(m.nombrado('Asignar caja a la PC Caja activa')!);
    m.raiz().querySelector<HTMLInputElement>('[data-caja="sin-caja"]')!.click();
    await m.listo();
    await m.enviar();
    const quitar = m.ctl.expectOne(`${P}/pcs/pc-a/reasignar`);
    expect(Object.keys(quitar.request.body as object)).toEqual(['cajaId']);
    expect(quitar.request.body).toEqual({ cajaId: null });
    quitar.flush(emitida('reasignarPc'), { status: 202, statusText: 'Accepted' });
    await m.listo();
    m.releer();
    await m.listo();
    expect(m.aviso()?.textContent).toContain('Se ordenó quitar la caja');

    await m.pulsar(m.nombrado('Asignar caja a la PC Caja activa')!);
    m.raiz().querySelector<HTMLInputElement>('[data-caja="cj-libre"]')!.click();
    await m.listo();
    await m.enviar();
    const poner = m.ctl.expectOne(`${P}/pcs/pc-a/reasignar`);
    expect(poner.request.body).toEqual({ cajaId: 'cj-libre' });
    poner.flush(emitida('reasignarPc'), { status: 202, statusText: 'Accepted' });
    await m.listo();
    m.releer();
    await m.listo();
  });

  it('con turno abierto «Asignar caja» queda deshabilitada y dice el motivo en texto', async () => {
    const m = await montar(TODAS, [
      caja('cj-1', 'Mostrador 1', { dispositivoId: 'pc-a', turnoAbierto: true }),
    ]);
    const b = m.nombrado('Asignar caja a la PC Caja activa')!;
    expect(b.getAttribute('aria-disabled')).toBe('true');
    const motivo = m.raiz().querySelector('[data-motivo-asignar]')!;
    expect(motivo.textContent).toContain('tiene un turno abierto');
    expect(b.getAttribute('aria-describedby')).toBe(motivo.id);
    await m.pulsar(b);
    expect(m.dialogo()).toBeNull();
    expect(await violacionesAxe(m.raiz())).toEqual([]);
  });

  it('mutación 6 y 7: un 409 no es éxito y se dice por su código; el foco va al aviso', async () => {
    const m = await montar(TODAS, [caja('cj-libre', 'Libre')]);
    await m.pulsar(m.nombrado('Asignar caja a la PC Caja activa')!);
    m.raiz().querySelector<HTMLInputElement>('[data-caja="cj-libre"]')!.click();
    await m.listo();
    await m.enviar();
    m.ctl
      .expectOne(`${P}/pcs/pc-a/reasignar`)
      .flush(
        { codigo: 'pos.caja.dispositivo_ya_asignado', mensaje: 'x' },
        { status: 409, statusText: 'Conflict' },
      );
    await m.listo();
    m.releer();
    await m.listo();
    const texto = m.aviso()?.textContent ?? '';
    expect(texto).toContain('Esa caja ya tiene otra PC asignada.');
    expect(texto).not.toContain('Se ordenó');
    expect(m.aviso()?.getAttribute('role')).toBe('alert');
    expect(m.foco()).toBe(m.aviso());

    await m.pulsar(m.nombrado('Reactivar la PC Caja suspendida')!);
    await m.pulsar(m.boton('Sí, reactivar'));
    m.ctl
      .expectOne(`${P}/pcs/pc-s/reactivar`)
      .flush(
        { codigo: 'syn.dispositivo.transicion_invalida', mensaje: 'x' },
        { status: 409, statusText: 'Conflict' },
      );
    await m.listo();
    m.releer();
    await m.listo();
    expect(m.aviso()?.textContent).toContain('no está en un estado que permita esa acción');
  });

  it('red o 5xx: «No se confirmó si se hizo» y se relee', async () => {
    const m = await montar(TODAS, []);
    await m.pulsar(m.nombrado('Reactivar la PC Caja suspendida')!);
    await m.pulsar(m.boton('Sí, reactivar'));
    m.ctl.expectOne(`${P}/pcs/pc-s/reactivar`).error(new ProgressEvent('error'));
    await m.listo();
    m.releer();
    await m.listo();
    expect(m.aviso()?.textContent).toContain('No se confirmó si se hizo');
    expect(m.aviso()?.textContent).not.toContain('Se ordenó');

    await m.pulsar(m.nombrado('Renombrar la PC Caja activa')!);
    await m.escribir('Otro nombre');
    await m.enviar();
    m.ctl
      .expectOne(`${P}/pcs/pc-a/renombrar`)
      .flush({ codigo: 'x' }, { status: 503, statusText: 'Unavailable' });
    await m.listo();
    m.releer();
    await m.listo();
    expect(m.aviso()?.textContent).toContain('No se confirmó si se hizo');
  });

  it('teclado: Esc cierra sin enviar y devuelve el foco; Tab da la vuelta dentro', async () => {
    const m = await montar(TODAS, []);
    const abrir = m.nombrado('Renombrar la PC Caja activa')!;
    await m.pulsar(abrir);
    const botones = Array.from(m.dialogo()!.querySelectorAll<HTMLElement>('input, button'));
    botones[botones.length - 1]!.focus();
    await m.tecla('Tab');
    expect(m.foco()).toBe(botones[0]);
    await m.tecla('Tab', true);
    expect(m.foco()).toBe(botones[botones.length - 1]);
    await m.tecla('Escape');
    expect(m.dialogo()).toBeNull();
    m.ctl.expectNone((p) => p.url.startsWith(`${P}/pcs/`));
    expect(m.foco()).toBe(abrir);
  });
});
