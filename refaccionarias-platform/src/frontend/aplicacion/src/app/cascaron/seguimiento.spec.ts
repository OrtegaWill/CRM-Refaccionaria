import { TestBed } from '@angular/core/testing';
import { SesionServicio } from '@nucleo';
import { PendientesCrmServicio } from '@nucleo/crm';
import { NotificacionServicio } from '@ui';
import { API, asentar, configurar, limpiar, respuestaDeInicio } from '../../pruebas/aplicacion';
import { Cascaron } from './cascaron';

// IT-061, parte 2 (SPEC-CRM-001 §6.1, puntos 10 y 11): «Seguimiento» en el menú, su contador y el sondeo de pendientes.
const PERMISOS = (...nombres: string[]) => nombres.map((permiso) => ({ permiso, limite: null }));
const SOLO_CRM = PERMISOS('ter.tercero.consultar', 'crm.actividad.registrar');
const PENDIENTES = (vencidas: number, paraHoy: number) => ({
  fecha: '2026-12-03',
  vencidas,
  paraHoy,
  porVencer: 0,
  primeras: [],
  documentos: [],
});
const PEND = `${API}/crm/pendientes`;
const enlaces = (el: HTMLElement) =>
  Array.from(el.querySelectorAll('nav a')).map((a) =>
    (a.textContent ?? '').replace(/­/g, '').replace(/\d+$/, '').trim(),
  );

async function entrar(
  ctl: ReturnType<typeof configurar>,
  permisos: { permiso: string; limite: null }[],
  modulos?: string[],
  usuario = 'ana',
) {
  const p = TestBed.inject(SesionServicio).iniciar(usuario, 'secreta-123');
  ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
  await p;
  ctl
    .expectOne(`${API}/core/sesiones/permisos`)
    .flush({ permisos, ...(modulos ? { modulosDeLaPc: modulos } : {}) });
  await Promise.resolve();
}

async function montar(opciones: {
  crm: boolean;
  permisos?: { permiso: string; limite: null }[];
  modulos?: string[];
}) {
  const ctl = configurar([{ path: '**', children: [] }], { banderas: { crm: opciones.crm } });
  await entrar(ctl, opciones.permisos ?? SOLO_CRM, opciones.modulos);
  const f = TestBed.createComponent(Cascaron);
  f.detectChanges();
  await asentar(f);
  return { ctl, f, el: f.nativeElement as HTMLElement };
}

describe('«Seguimiento» en el menú (IT-061; SPEC-CRM-001 §6.1, punto 10)', () => {
  afterEach(() => {
    vi.useRealTimers();
    limpiar();
  });

  it('con la bandera apagada: ni menú, ni «Ir a», ni una sola petición a /crm', async () => {
    const m = await montar({ crm: false });
    expect(enlaces(m.el)).not.toContain('Seguimiento');
    m.ctl.expectNone((r) => r.url.includes('/crm'));
    expect(m.el.querySelector('[data-pendientes]')).toBeNull();
  });

  it('encendida y con permiso: aparece, pide los pendientes y el contador tiene nombre accesible', async () => {
    const m = await montar({ crm: true });
    m.ctl.expectOne(PEND).flush(PENDIENTES(2, 1));
    await asentar(m.f);
    const a = Array.from(m.el.querySelectorAll('nav a')).find((x) =>
      (x.getAttribute('aria-label') ?? '').startsWith('Seguimiento'),
    ) as HTMLElement;
    expect(a.getAttribute('aria-label')).toBe('Seguimiento, 3 pendientes');
    expect(a.querySelector('[data-pendientes]')?.textContent?.trim()).toBe('3');
    expect(a.getAttribute('href')).toBe('/seguimiento');
  });

  it('el rótulo «Seguimiento» se parte con guion blando y el nombre accesible queda limpio (IT-078)', async () => {
    const m = await montar({ crm: true });
    m.ctl.expectOne(PEND).flush(PENDIENTES(0, 0));
    await asentar(m.f);
    const a = m.el.querySelector('nav a[href="/seguimiento"]') as HTMLElement;
    const rotulo = a.querySelector('.rotulo')?.textContent?.trim() ?? '';
    expect(rotulo).toBe('Segui\u00ADmien\u00ADto');
    expect(a.getAttribute('aria-label')).toBe('Seguimiento');
  });

  it('con uno es «1 pendiente» y en cero no aparece el número', async () => {
    const m = await montar({ crm: true });
    m.ctl.expectOne(PEND).flush(PENDIENTES(1, 0));
    await asentar(m.f);
    const rotulo = () =>
      Array.from(m.el.querySelectorAll('nav a'))
        .map((x) => x.getAttribute('aria-label'))
        .find((x) => x?.startsWith('Seguimiento'));
    expect(rotulo()).toBe('Seguimiento, 1 pendiente');
    TestBed.inject(PendientesCrmServicio)['_datos'].set(PENDIENTES(0, 0));
    await asentar(m.f);
    expect(rotulo()).toBe('Seguimiento');
    expect(m.el.querySelector('[data-pendientes]')).toBeNull();
  });

  it('sin ningún permiso de CRM: ni menú ni peticiones, aunque la bandera esté encendida', async () => {
    const m = await montar({ crm: true, permisos: PERMISOS('ter.tercero.consultar') });
    expect(enlaces(m.el)).not.toContain('Seguimiento');
    m.ctl.expectNone((r) => r.url.includes('/crm'));
  });

  it('IT-319, BR-CORE-003: con el cambio de contraseña obligatorio no pide los pendientes; al cambiarla, sí', async () => {
    const ctl = configurar([{ path: '**', children: [] }], { banderas: { crm: true } });
    const sesion = TestBed.inject(SesionServicio);
    const p = sesion.iniciar('ana', 'provisional');
    ctl
      .expectOne(`${API}/core/sesiones`)
      .flush({ ...respuestaDeInicio(), debeCambiarContrasena: true });
    await p;
    ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: SOLO_CRM });
    const f = TestBed.createComponent(Cascaron);
    f.detectChanges();
    await asentar(f);
    ctl.expectNone((r) => r.url.includes('/crm'));
    const cambio = sesion.cambiarContrasena('provisional', 'abcd');
    ctl
      .expectOne(`${API}/core/sesiones/contrasena`)
      .flush(null, { status: 204, statusText: 'No Content' });
    await cambio;
    await asentar(f);
    ctl.expectOne(PEND).flush(PENDIENTES(1, 0));
  });

  it('con el módulo no admitido en esta PC: ni menú ni peticiones', async () => {
    const m = await montar({ crm: true, modulos: ['ter', 'ven'] });
    expect(enlaces(m.el)).not.toContain('Seguimiento');
    m.ctl.expectNone((r) => r.url.includes('/crm'));
  });

  it('cada 5 minutos con la ventana visible se vuelve a pedir; al salir se detiene y el número se borra', async () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] });
    const m = await montar({ crm: true });
    m.ctl.expectOne(PEND).flush(PENDIENTES(2, 1));
    await asentar(m.f);
    vi.advanceTimersByTime(5 * 60_000);
    m.ctl.expectOne(PEND).flush(PENDIENTES(2, 2));
    TestBed.inject(SesionServicio).cerrarLocal('usuario');
    await asentar(m.f);
    vi.advanceTimersByTime(30 * 60_000);
    m.ctl.expectNone(PEND);
    expect(TestBed.inject(PendientesCrmServicio).datos()).toBeNull();
    expect(m.el.querySelector('[data-pendientes]')).toBeNull();
  });

  it('al cambiar de usuario se detiene lo del anterior y el nuevo empieza de cero; sin permiso no vuelve a pedir', async () => {
    const m = await montar({ crm: true });
    m.ctl.expectOne(PEND).flush(PENDIENTES(4, 0));
    await asentar(m.f);
    TestBed.inject(SesionServicio).cerrarLocal('usuario');
    await asentar(m.f);
    expect(TestBed.inject(PendientesCrmServicio).contador()).toBe(0);
    await entrar(m.ctl, SOLO_CRM, undefined, 'beto');
    await asentar(m.f);
    m.ctl.expectOne(PEND).flush(PENDIENTES(0, 5));
    await asentar(m.f);
    expect(TestBed.inject(PendientesCrmServicio).contador()).toBe(5);
    TestBed.inject(SesionServicio).cerrarLocal('usuario');
    await asentar(m.f);
    await entrar(m.ctl, PERMISOS('ter.tercero.consultar'), ['ter'], 'carla');
    await asentar(m.f);
    m.ctl.expectNone(PEND);
    expect(TestBed.inject(PendientesCrmServicio).contador()).toBe(0);
  });

  it('IT-1336, AC-1336-4: bloquear no vacía los pendientes ni el número; desbloquear los pide una vez; cerrar sesión no deja nada', async () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] });
    const m = await montar({ crm: true });
    const sesion = TestBed.inject(SesionServicio);
    const pendientes = TestBed.inject(PendientesCrmServicio);
    const numero = () => m.el.querySelector('nav [data-pendientes]')?.textContent?.trim();
    m.ctl.expectOne(PEND).flush(PENDIENTES(2, 1));
    await asentar(m.f);
    expect(numero()).toBe('3');
    sesion.bloquear();
    await asentar(m.f);
    expect(m.el.querySelector('app-pantalla-bloqueo')).not.toBeNull();
    expect(pendientes.datos()).toEqual(PENDIENTES(2, 1));
    expect(numero()).toBe('3');
    // Con la pantalla bloqueada el sondeo se pausa.
    vi.advanceTimersByTime(30 * 60_000);
    m.ctl.expectNone(PEND);
    const desbloqueo = sesion.desbloquear('secreta-123');
    m.ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio(2));
    await desbloqueo;
    m.ctl.match((r) => r.method === 'DELETE');
    m.ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: SOLO_CRM });
    await asentar(m.f);
    // Mientras llega la respuesta se sigue viendo lo último.
    expect(numero()).toBe('3');
    m.ctl.expectOne(PEND).flush(PENDIENTES(0, 4));
    await asentar(m.f);
    m.ctl.expectNone(PEND);
    expect(numero()).toBe('4');
    expect(TestBed.inject(NotificacionServicio).actual()).toBeNull();
    sesion.cerrarLocal('usuario');
    await asentar(m.f);
    expect(pendientes.datos()).toBeNull();
    expect(pendientes.contador()).toBe(0);
  });

  it('IT-1336: con la pantalla por reautenticar también se conservan el número y los datos', async () => {
    const m = await montar({ crm: true });
    const sesion = TestBed.inject(SesionServicio);
    const pendientes = TestBed.inject(PendientesCrmServicio);
    m.ctl.expectOne(PEND).flush(PENDIENTES(1, 1));
    await asentar(m.f);
    sesion.vencer();
    await asentar(m.f);
    expect(sesion.estado()).toBe('reautenticacion');
    expect(pendientes.contador()).toBe(2);
    expect(m.el.querySelector('nav [data-pendientes]')?.textContent?.trim()).toBe('2');
  });

  it('solo teclado: el enlace de Seguimiento se alcanza con Tab y tiene foco visible por el mismo estilo del riel', async () => {
    const m = await montar({ crm: true });
    m.ctl.expectOne(PEND).flush(PENDIENTES(1, 1));
    await asentar(m.f);
    const a = Array.from(m.el.querySelectorAll<HTMLAnchorElement>('nav a')).find((x) =>
      (x.getAttribute('aria-label') ?? '').startsWith('Seguimiento'),
    )!;
    expect(a.tabIndex).toBe(0);
    a.focus();
    expect(document.activeElement).toBe(a);
    // El número es decorativo: el nombre accesible ya lo dice; no se lee dos veces.
    expect(a.querySelector('[data-pendientes]')?.getAttribute('aria-hidden')).toBe('true');
  });
});
