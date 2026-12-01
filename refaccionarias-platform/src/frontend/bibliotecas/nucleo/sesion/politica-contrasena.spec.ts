import { describe, expect, it } from 'vitest';
import {
  AYUDA_CONTRASENA,
  POLITICA_CONTRASENA,
  errorDeLargoDeContrasena,
  motivosDePolitica,
} from './politica-contrasena';

describe('Política de contraseña en el cliente (IT-019, DEC-085)', () => {
  it('la guía es de 4 a 8 caracteres y la ayuda lo dice', () => {
    expect(POLITICA_CONTRASENA).toEqual({ minimo: 4, maximo: 8 });
    expect(AYUDA_CONTRASENA).toContain('De 4 a 8 caracteres');
  });

  it('el largo: 3 y 9 fallan; 4 y 8 pasan', () => {
    expect(errorDeLargoDeContrasena('abc')).toContain('de 4 a 8 caracteres');
    expect(errorDeLargoDeContrasena('abcdefghi')).toContain('de 4 a 8 caracteres');
    expect(errorDeLargoDeContrasena('abcd')).toBeNull();
    expect(errorDeLargoDeContrasena('abcdefgh')).toBeNull();
    expect(errorDeLargoDeContrasena('')).not.toBeNull();
  });

  it('mapea cada código de la política a su motivo, sin repetir y descartando los desconocidos', () => {
    const cuerpo = (...c: string[]) =>
      ({ codigo: 'x', detalle: c.map((mensaje) => ({ campo: 'contrasena', mensaje })) }) as never;
    expect(motivosDePolitica(cuerpo('largo'))).toEqual([
      'no tiene el largo permitido (de 4 a 8 caracteres)',
    ]);
    expect(motivosDePolitica(cuerpo('contiene-usuario'))).toEqual(['contiene el nombre de acceso']);
    expect(motivosDePolitica(cuerpo('comun'))).toEqual(['es demasiado común']);
    expect(motivosDePolitica(cuerpo('repetida'))).toEqual(['es igual a la actual o a la anterior']);
    expect(motivosDePolitica(cuerpo('comun', 'comun', 'otro'))).toEqual(['es demasiado común']);
    expect(motivosDePolitica(null)).toEqual([]);
    expect(motivosDePolitica({ codigo: 'x' } as never)).toEqual([]);
  });
});
