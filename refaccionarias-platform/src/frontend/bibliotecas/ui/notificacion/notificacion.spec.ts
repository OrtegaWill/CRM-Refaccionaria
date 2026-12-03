import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '../pruebas/axe';
import { textoDeEstilos } from '../pruebas/estilos';
import { DURACION_NOTIFICACION, NotificacionServicio } from './notificacion.servicio';
import { Notificaciones } from './notificaciones';

@Component({
  imports: [Notificaciones],
  template: `<button id="otro">Otro</button><ui-notificaciones />`,
})
class Anfitrion {}

function montar() {
  const f = TestBed.createComponent(Anfitrion);
  f.detectChanges();
  const el: HTMLElement = f.nativeElement;
  const servicio = TestBed.inject(NotificacionServicio);
  const region = el.querySelector('[aria-live]') as HTMLElement;
  const textos = () => Array.from(region.querySelectorAll('.texto')).map((t) => t.textContent);
  const avanzar = (ms: number) => {
    vi.advanceTimersByTime(ms);
    f.detectChanges();
  };
  return { f, el, servicio, region, textos, avanzar };
}

describe('Notificación breve (IT-010, criterios 3 y 6; diseno-interfaz.md §4 y §9)', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => {
    TestBed.inject(NotificacionServicio).limpiar();
    vi.useRealTimers();
  });

  it('la región aria-live="polite" existe desde el inicio, aun vacía, y axe sin violaciones', async () => {
    const { el, region } = montar();
    vi.useRealTimers(); // axe usa temporizadores propios
    expect(region.getAttribute('aria-live')).toBe('polite');
    expect(region.getAttribute('aria-atomic')).toBe('true');
    expect(region.textContent?.trim()).toBe('');
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('el mensaje aparece dentro de la región aria-live y axe sin violaciones (criterio 6)', async () => {
    const { f, el, servicio, region, textos } = montar();
    servicio.mostrar('Cliente guardado');
    f.detectChanges();
    expect(region.contains(region.querySelector('.nota'))).toBe(true);
    expect(textos()).toEqual(['Cliente guardado']);
    vi.useRealTimers(); // axe usa temporizadores propios
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('dura 3 segundos por omisión: sigue a los 2 999 ms y desaparece a los 3 000 (criterio 6)', () => {
    const { f, servicio, textos, avanzar } = montar();
    expect(DURACION_NOTIFICACION).toBe(3000);
    servicio.mostrar('Guardado');
    f.detectChanges();
    avanzar(2999);
    expect(textos()).toEqual(['Guardado']);
    avanzar(1);
    expect(textos()).toEqual([]);
  });

  it('acepta otra duración', () => {
    const { f, servicio, textos, avanzar } = montar();
    servicio.mostrar('Largo', { duracion: 5000 });
    f.detectChanges();
    avanzar(4999);
    expect(textos()).toEqual(['Largo']);
    avanzar(1);
    expect(textos()).toEqual([]);
  });

  it('no toma el foco (criterio 6)', () => {
    const { f, el, servicio } = montar();
    const otro = el.querySelector('#otro') as HTMLButtonElement;
    otro.focus();
    servicio.mostrar('Guardado');
    f.detectChanges();
    expect(document.activeElement).toBe(otro);
    expect(el.contains(document.activeElement)).toBe(true);
  });

  it('se puede cerrar con su botón, que tiene nombre accesible (criterio 6)', () => {
    const { f, el, servicio, textos } = montar();
    servicio.mostrar('Guardado');
    f.detectChanges();
    const cerrar = el.querySelector('.nota button') as HTMLButtonElement;
    expect(cerrar.getAttribute('aria-label')).toBe('Cerrar notificación');
    cerrar.click();
    f.detectChanges();
    expect(textos()).toEqual([]);
  });

  it('en cola: una a la vez, cada una con su propio tiempo', () => {
    const { f, servicio, textos, avanzar } = montar();
    servicio.mostrar('Primera');
    servicio.mostrar('Segunda');
    f.detectChanges();
    expect(textos()).toEqual(['Primera']);
    expect(servicio.enEspera()).toBe(1);
    expect(f.nativeElement.querySelector('.espera')?.textContent).toBe('+1');
    avanzar(3000);
    expect(textos()).toEqual(['Segunda']);
    avanzar(2999);
    expect(textos()).toEqual(['Segunda']);
    avanzar(1);
    expect(textos()).toEqual([]);
  });

  it('reemplazar sustituye a la que se ve y a la cola', () => {
    const { f, servicio, textos, avanzar } = montar();
    servicio.mostrar('Primera');
    servicio.mostrar('Segunda');
    servicio.mostrar('Urgente', { reemplazar: true });
    f.detectChanges();
    expect(textos()).toEqual(['Urgente']);
    expect(servicio.enEspera()).toBe(0);
    avanzar(3000);
    expect(textos()).toEqual([]);
  });

  it('cerrar la que se ve da paso a la siguiente con tiempo completo', () => {
    const { f, servicio, textos, avanzar } = montar();
    servicio.mostrar('Primera');
    servicio.mostrar('Segunda');
    avanzar(2000);
    servicio.cerrar();
    f.detectChanges();
    expect(textos()).toEqual(['Segunda']);
    avanzar(2999);
    expect(textos()).toEqual(['Segunda']);
    avanzar(1);
    expect(textos()).toEqual([]);
  });

  it('el mismo texto dos veces seguidas se vuelve a poner (nuevo nodo, se vuelve a anunciar)', () => {
    const { f, servicio, region, avanzar } = montar();
    servicio.mostrar('Guardado');
    f.detectChanges();
    const primero = region.querySelector('.nota');
    avanzar(3000);
    servicio.mostrar('Guardado');
    f.detectChanges();
    expect(region.querySelector('.nota')).not.toBeNull();
    expect(region.querySelector('.nota')).not.toBe(primero);
  });

  it('reemplazar con el mismo texto crea un nodo nuevo, para que se vuelva a anunciar', () => {
    const { f, servicio, region } = montar();
    servicio.mostrar('Guardado');
    f.detectChanges();
    const primero = region.querySelector('.nota');
    servicio.mostrar('Guardado', { reemplazar: true });
    f.detectChanges();
    expect(region.querySelector('.nota')).not.toBe(primero);
  });

  it('respeta «reducir movimiento»: la animación se apaga', () => {
    montar();
    expect(textoDeEstilos()).toMatch(
      /prefers-reduced-motion:\s*reduce\)\s*\{[^}]*\.nota[^{]*\{[^}]*animation:\s*none/,
    );
  });

  it('IT-057: el aviso va arriba, en la barra superior, y no sobre el pie de la pantalla; fuera de él los clics pasan', () => {
    const { f, servicio } = montar();
    servicio.mostrar('Cliente guardado');
    f.detectChanges();
    const css = textoDeEstilos();
    const host =
      /\[_nghost[^{]*\{([^}]*z-index:\s*var\(--z-notificacion\)[^}]*)\}/.exec(css)?.[1] ?? '';
    expect(host).toMatch(/top:\s*0/);
    expect(host).toMatch(/height:\s*var\(--topbar-height\)/);
    expect(host).not.toMatch(/bottom\s*:|right\s*:/);
    expect(host).toMatch(/pointer-events:\s*none/);
    expect(css).toMatch(/\.nota[^{]*\{[^}]*pointer-events:\s*auto/);
  });

  describe('SC-007: pausa con el cursor o el foco (IT-012, criterio 8)', () => {
    const nota = (el: HTMLElement) => el.querySelector('.nota') as HTMLElement;

    it('el cursor encima detiene el tiempo y al salir corre lo que quedaba', () => {
      const { f, el, servicio, textos, avanzar } = montar();
      servicio.mostrar('Guardado');
      f.detectChanges();
      avanzar(1000);
      nota(el).dispatchEvent(new Event('pointerenter'));
      avanzar(60_000);
      expect(textos()).toEqual(['Guardado']);
      expect(servicio.pausada()).toBe(true);
      nota(el).dispatchEvent(new Event('pointerleave'));
      expect(servicio.pausada()).toBe(false);
      avanzar(1999);
      expect(textos()).toEqual(['Guardado']);
      avanzar(1);
      expect(textos()).toEqual([]);
    });

    it('el foco dentro detiene el tiempo y al salir se reanuda', () => {
      const { f, el, servicio, textos, avanzar } = montar();
      servicio.mostrar('Guardado');
      f.detectChanges();
      avanzar(2000);
      const boton = nota(el).querySelector('button') as HTMLButtonElement;
      boton.focus();
      avanzar(10_000);
      expect(textos()).toEqual(['Guardado']);
      boton.blur();
      avanzar(999);
      expect(textos()).toEqual(['Guardado']);
      avanzar(1);
      expect(textos()).toEqual([]);
    });

    it('con cursor y foco a la vez solo corre cuando ya no queda ninguno', () => {
      const { f, el, servicio, textos, avanzar } = montar();
      servicio.mostrar('Guardado');
      f.detectChanges();
      servicio.pausar('cursor');
      servicio.pausar('foco');
      servicio.reanudar('cursor');
      avanzar(10_000);
      expect(textos()).toEqual(['Guardado']);
      servicio.reanudar('foco');
      avanzar(3000);
      expect(textos()).toEqual([]);
      expect(nota(el)).toBeNull();
    });

    it('si nadie la toca conserva sus 3 segundos', () => {
      const { f, servicio, textos, avanzar } = montar();
      servicio.mostrar('Guardado');
      f.detectChanges();
      avanzar(2999);
      expect(textos()).toEqual(['Guardado']);
      avanzar(1);
      expect(textos()).toEqual([]);
    });

    it('pausar sin notificación no hace nada y la siguiente empieza sin pausa', () => {
      const { f, servicio, textos, avanzar } = montar();
      servicio.pausar('cursor');
      expect(servicio.pausada()).toBe(false);
      servicio.mostrar('Primera');
      servicio.mostrar('Segunda');
      f.detectChanges();
      servicio.pausar('cursor');
      servicio.cerrar();
      f.detectChanges();
      expect(servicio.pausada()).toBe(false);
      avanzar(3000);
      expect(textos()).toEqual([]);
    });
  });

  it('el «+N» lleva texto accesible y el símbolo se oculta al lector (SC-007, criterio 8)', async () => {
    const { f, el, servicio } = montar();
    servicio.mostrar('Primera');
    servicio.mostrar('Segunda');
    f.detectChanges();
    expect(el.querySelector('.espera')?.getAttribute('aria-hidden')).toBe('true');
    expect(el.querySelector('.solo-lector')?.textContent).toBe('Hay 1 notificación más en espera');
    servicio.mostrar('Tercera');
    f.detectChanges();
    expect(el.querySelector('.solo-lector')?.textContent).toBe(
      'Hay 2 notificaciones más en espera',
    );
    vi.useRealTimers();
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('la capa sale del token --z-notificacion y no de un número suelto (DEC-076)', () => {
    montar();
    const css = textoDeEstilos();
    expect(css).toMatch(/z-index:\s*var\(--z-notificacion\)/);
    expect(css).not.toMatch(/z-index:\s*\d/);
  });
});
