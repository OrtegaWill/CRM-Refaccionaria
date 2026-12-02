import { ErrorHandler } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import {
  ActualizacionServicio,
  ManejadorDeErrores,
  RECARGAR_PAGINA,
  esFalloDeFragmento,
} from './actualizacion.servicio';

describe('Versión nueva con la aplicación abierta (IT-035, H4)', () => {
  it.each([
    'Failed to fetch dynamically imported module: https://x.test/chunk-ABC123.js',
    'error loading dynamically imported module: https://x.test/chunk-ABC123.js',
    'Importing a module script failed.',
    'Loading chunk 12 failed.',
    'Failed to load module script: Expected a JavaScript module script but the server responded with a MIME type of "text/html".',
  ])('H4: reconoce el fallo de un fragmento que ya no existe: %s', (mensaje) => {
    expect(esFalloDeFragmento(new TypeError(mensaje))).toBe(true);
  });

  it('H4: un error cualquiera no es un fragmento perdido', () => {
    expect(esFalloDeFragmento(new Error('Cannot read properties of undefined'))).toBe(false);
    expect(esFalloDeFragmento('Failed to fetch dynamically imported module')).toBe(false);
    expect(esFalloDeFragmento(null)).toBe(false);
    expect(esFalloDeFragmento(new Error('Failed to fetch'))).toBe(false);
  });

  function montar() {
    const recargar = vi.fn();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: RECARGAR_PAGINA, useValue: recargar },
        { provide: ErrorHandler, useClass: ManejadorDeErrores },
      ],
    });
    return { recargar, servicio: TestBed.inject(ActualizacionServicio) };
  }

  it('H4: detectar avisa que hay versión nueva y nunca recarga por sí solo', () => {
    const { servicio, recargar } = montar();
    expect(servicio.hayVersionNueva()).toBe(false);
    expect(servicio.detectar(new Error('otro'))).toBe(false);
    expect(servicio.hayVersionNueva()).toBe(false);
    expect(servicio.detectar(new TypeError('Failed to fetch dynamically imported module: x'))).toBe(
      true,
    );
    expect(servicio.hayVersionNueva()).toBe(true);
    expect(recargar).not.toHaveBeenCalled();
  });

  it('H4: recargar solo recarga cuando se le pide', () => {
    const { servicio, recargar } = montar();
    servicio.recargar();
    expect(recargar).toHaveBeenCalledTimes(1);
  });

  it('H4: el manejador global de errores también detecta el fragmento perdido', () => {
    const consola = vi.spyOn(console, 'error').mockImplementation(() => undefined);
    const { servicio, recargar } = montar();
    TestBed.inject(ErrorHandler).handleError(
      new TypeError('Failed to fetch dynamically imported module: x'),
    );
    expect(servicio.hayVersionNueva()).toBe(true);
    expect(recargar).not.toHaveBeenCalled();
    consola.mockRestore();
  });
});
