import { TestBed } from '@angular/core/testing';
import { CLAVE_TEMA, TemaServicio } from './tema.servicio';

/** Criterio 5 de IT-002: el tema se aplica por clase en la raíz y se conserva al recargar. */
describe('TemaServicio (IT-002, criterio 5)', () => {
  const raiz = document.documentElement;

  function recargar(): TemaServicio {
    TestBed.resetTestingModule();
    return TestBed.inject(TemaServicio);
  }

  beforeEach(() => {
    localStorage.clear();
    raiz.classList.remove('theme-light', 'theme-dark');
  });

  it('sin preferencia guardada aplica el tema claro por clase en la raíz', () => {
    const servicio = recargar();
    expect(servicio.tema()).toBe('claro');
    expect(raiz.classList.contains('theme-light')).toBe(true);
    expect(raiz.classList.contains('theme-dark')).toBe(false);
  });

  it('alternar cambia la clase de la raíz y deja una sola', () => {
    const servicio = recargar();
    servicio.alternar();
    expect(servicio.tema()).toBe('oscuro');
    expect(raiz.classList.contains('theme-dark')).toBe(true);
    expect(raiz.classList.contains('theme-light')).toBe(false);
    servicio.alternar();
    expect(raiz.classList.contains('theme-light')).toBe(true);
    expect(raiz.classList.contains('theme-dark')).toBe(false);
  });

  it('guarda la preferencia y la conserva al recargar', () => {
    recargar().establecer('oscuro');
    expect(localStorage.getItem(CLAVE_TEMA)).toBe('oscuro');
    raiz.classList.remove('theme-dark');
    const nuevo = recargar();
    expect(nuevo.tema()).toBe('oscuro');
    expect(raiz.classList.contains('theme-dark')).toBe(true);
  });

  it('ignora un valor guardado que no es un tema', () => {
    localStorage.setItem(CLAVE_TEMA, 'rosa');
    expect(recargar().tema()).toBe('claro');
  });

  it('sin almacenamiento disponible sigue aplicando el tema', () => {
    const espia = vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('bloqueado');
    });
    const servicio = recargar();
    expect(() => servicio.establecer('oscuro')).not.toThrow();
    expect(raiz.classList.contains('theme-dark')).toBe(true);
    espia.mockRestore();
  });
});
