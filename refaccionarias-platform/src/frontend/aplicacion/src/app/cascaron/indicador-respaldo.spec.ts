import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { INTERVALO_RESPALDO_MS, IndicadorRespaldo, presentarRespaldo } from './indicador-respaldo';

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
