import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { SesionServicio } from '@nucleo';
import {
  API,
  asentar,
  conSesion,
  configurar,
  limpiar,
  respuestaDeInicio,
} from '../../pruebas/aplicacion';
import {
  INTERVALO_RESPALDO_MS,
  IndicadorRespaldo,
  presentarRespaldo,
  presentarTareas,
} from './indicador-respaldo';

const URL = `${API}/core/respaldos/estado`;
const VERDE = {
  ultimoRespaldoEn: '2026-12-01T03:00:00-06:00',
  resultado: 'correcto',
  semaforo: 'verde',
  discoUsoPorcentaje: 40,
};
const PERMISO = [{ permiso: 'core.respaldo.consultar', limite: null }];

async function montar(encendida = true, permisos = PERMISO) {
  const ctl = configurar([], { banderas: { core002: encendida } });
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(IndicadorRespaldo);
  f.detectChanges();
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Indicador de respaldo (IT-020, alcance 9; SPEC-CORE-002 §5.1 y §8)', () => {
  afterEach(() => {
    vi.useRealTimers();
    limpiar();
  });

  it('se consulta al abrir y muestra verde con texto', async () => {
    const { f, ctl, el } = await montar();
    ctl.expectOne(URL).flush(VERDE);
    await asentar(f);
    const i = el.querySelector('[data-respaldo]') as HTMLElement;
    expect(i.dataset['semaforo']).toBe('verde');
    expect(i.textContent).toContain('Respaldo al día');
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('rojo si el servidor lo marca: fallido, sin respaldo o atrasado, siempre con texto', async () => {
    expect(presentarRespaldo({ resultado: 'fallido', semaforo: 'rojo' }).texto).toBe(
      'Respaldo fallido',
    );
    expect(presentarRespaldo({ resultado: 'sin-respaldo', semaforo: 'rojo' }).texto).toBe(
      'Sin respaldo',
    );
    const viejo = presentarRespaldo({
      resultado: 'correcto',
      semaforo: 'rojo',
      ultimoRespaldoEn: '2026-11-29T03:00:00Z',
    });
    expect(viejo.texto).toBe('Respaldo atrasado');
    expect(viejo.tono).toBe('peligro');
    const { f, ctl, el } = await montar();
    ctl.expectOne(URL).flush({ resultado: 'fallido', semaforo: 'rojo', ultimoRespaldoEn: null });
    await asentar(f);
    expect(el.querySelector('[data-semaforo="rojo"]')?.textContent).toContain('Respaldo fallido');
  });

  it('IT-029: con el cambio de contraseña pendiente no consulta; al cambiarla, consulta de inmediato', async () => {
    const { f, ctl, el } = await montar();
    ctl.expectOne(URL).flush(VERDE);
    await asentar(f);
    TestBed.inject(SesionServicio).exigirCambioDeContrasena();
    await asentar(f);
    const p = TestBed.inject(SesionServicio).cambiarContrasena('actual-123', 'nueva-123456');
    ctl.expectOne(`${API}/core/sesiones/contrasena`).flush(null, { status: 204, statusText: 'x' });
    await p;
    await asentar(f);
    ctl.expectOne(URL).flush({ ...VERDE, semaforo: 'rojo', resultado: 'fallido' });
    await asentar(f);
    expect(el.querySelector('[data-semaforo="rojo"]')).not.toBeNull();
  });

  it('IT-029: iniciar sesión con el cambio obligatorio pendiente no consulta el respaldo todavía', async () => {
    const ctl = configurar([], { banderas: { core002: true } });
    const sesion = TestBed.inject(SesionServicio);
    const p = sesion.iniciar('ana', 'secreta-123');
    ctl
      .expectOne(`${API}/core/sesiones`)
      .flush({ ...respuestaDeInicio(), debeCambiarContrasena: true });
    await p;
    ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: PERMISO });
    await Promise.resolve();
    const f = TestBed.createComponent(IndicadorRespaldo);
    f.detectChanges();
    await asentar(f);
    ctl.expectNone(URL);
  });

  it('se vuelve a consultar cada 15 minutos', async () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] });
    const { f, ctl } = await montar();
    ctl.expectOne(URL).flush(VERDE);
    await asentar(f);
    vi.advanceTimersByTime(INTERVALO_RESPALDO_MS - 1);
    ctl.expectNone(URL);
    vi.advanceTimersByTime(1);
    ctl.expectOne(URL).flush({ ...VERDE, semaforo: 'rojo', resultado: 'fallido' });
    await asentar(f);
    expect(f.nativeElement.querySelector('[data-semaforo]').dataset.semaforo).toBe('rojo');
    expect(INTERVALO_RESPALDO_MS).toBe(900_000);
  });

  it('si la consulta falla muestra «sin dato», sin inventar un color', async () => {
    const { f, ctl, el } = await montar();
    ctl.expectOne(URL).flush({}, { status: 500, statusText: 'x' });
    await asentar(f);
    expect(el.querySelector('[data-respaldo]')?.textContent).toContain('sin dato');
    expect(el.querySelector('[data-semaforo="sin-dato"]')).not.toBeNull();
  });

  it('CP-CORE-56: avisa de las tareas que siguen fallando, con su nombre y su última falla', async () => {
    const { f, ctl, el } = await montar();
    ctl.expectOne(URL).flush({
      ...VERDE,
      tareasFallidas: [
        {
          tarea: 'syn.bandeja.purga',
          falloEn: '2026-12-01T03:00:00Z',
          detalle: 'TimeoutException',
        },
        { tarea: 'prueba.otra', falloEn: '2026-12-01T04:00:00Z', detalle: null },
      ],
    });
    await asentar(f);
    const i = el.querySelector('[data-tareas]') as HTMLElement;
    expect(i.textContent).toContain('2 tareas con falla');
    expect(i.textContent).toContain('syn.bandeja.purga: falló el');
    expect(i.textContent).toContain('(TimeoutException)');
    expect(i.textContent).toContain('prueba.otra');
    expect(el.querySelector('[data-semaforo="verde"]')).not.toBeNull();
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('CP-CORE-56: el detalle de las fallas se abre y se cierra con el teclado, sin depender del puntero', async () => {
    const { f, ctl, el } = await montar();
    ctl.expectOne(URL).flush({
      ...VERDE,
      tareasFallidas: [
        { tarea: 'prueba.uno', falloEn: '2026-12-01T03:00:00Z', detalle: 'TimeoutException' },
        { tarea: 'prueba.dos', falloEn: '2026-12-01T04:00:00Z', detalle: null },
      ],
    });
    await asentar(f);
    const d = el.querySelector('details[data-tareas]') as HTMLDetailsElement;
    const s = d.querySelector('summary') as HTMLElement;
    // `summary` es enfocable y se activa con Intro o Espacio de forma nativa (jsdom solo simula el clic).
    expect(s.textContent).toContain('2 tareas con falla');
    expect(d.open).toBe(false);
    s.click();
    expect(d.open).toBe(true);
    const renglones = [...d.querySelectorAll('li')].map((li) => li.textContent ?? '');
    expect(renglones).toHaveLength(2);
    expect(renglones[0]).toContain('prueba.uno: falló el');
    expect(renglones[0]).toContain('(TimeoutException)');
    expect(renglones[1]).toContain('prueba.dos');
    expect(d.textContent).toContain('Avisa al administrador.');
    expect(await violacionesAxe(el)).toEqual([]);
    const enLaLista = d.querySelector('li') as HTMLElement;
    enLaLista.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    expect(d.open).toBe(false);
    expect(document.activeElement).toBe(s);
  });

  it('CP-CORE-56: sin tareas fallando no hay aviso; con una, en singular', async () => {
    expect(
      presentarTareas({ resultado: 'correcto', semaforo: 'verde', tareasFallidas: [] }),
    ).toBeNull();
    expect(presentarTareas(null)).toBeNull();
    const una = presentarTareas({
      resultado: 'correcto',
      semaforo: 'verde',
      tareasFallidas: [{ tarea: 'a', falloEn: '2026-12-01T03:00:00Z' }],
    });
    expect(una?.texto).toBe('1 tarea con falla');
    expect(una?.tono).toBe('peligro');
    const { f, ctl, el } = await montar();
    ctl.expectOne(URL).flush(VERDE);
    await asentar(f);
    expect(el.querySelector('[data-tareas]')).toBeNull();
  });

  it('sin core.respaldo.consultar no consulta ni se dibuja', async () => {
    const { ctl, el } = await montar(true, [{ permiso: 'core.usuario.administrar', limite: null }]);
    ctl.expectNone(URL);
    expect(el.querySelector('[data-respaldo]')).toBeNull();
  });

  it('criterio 8: con la bandera apagada no consulta ni se dibuja', async () => {
    const { ctl, el } = await montar(false);
    ctl.expectNone(URL);
    expect(el.querySelector('[data-respaldo]')).toBeNull();
  });
});
