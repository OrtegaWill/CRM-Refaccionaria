// IT-1150 B (DEC-345): el nombre de la organización con que nace la instalación. Por omisión no cambia («Organizacion de
// prueba», lo que ven los demás recorridos); el recorrido `manual` pide uno neutro, sin palabras prohibidas.
import { describe, expect, it } from 'vitest';
import { buscarPalabrasProhibidas } from '../manual/comprobar-manual.mjs';
import { ORGANIZACION_DE_PRUEBA, argumentosPrimeraConfiguracion } from './entorno-real.mjs';
import { ORGANIZACION, entorno } from './manual.mjs';

const organizacionDe = (args) => args[args.indexOf('--organizacion') + 1];

describe('organización de la instalación del recorrido', () => {
  it('por omisión sigue siendo «Organizacion de prueba»', () => {
    expect(ORGANIZACION_DE_PRUEBA).toBe('Organizacion de prueba');
    expect(organizacionDe(argumentosPrimeraConfiguracion())).toBe('Organizacion de prueba');
    expect(organizacionDe(argumentosPrimeraConfiguracion({}))).toBe('Organizacion de prueba');
  });

  it('el recorrido manual nace con «Refaccionaria Sucursal Centro» y nada más cambia', () => {
    expect(entorno()).toEqual({ organizacion: 'Refaccionaria Sucursal Centro' });
    const manual = argumentosPrimeraConfiguracion(entorno());
    expect(organizacionDe(manual)).toBe('Refaccionaria Sucursal Centro');
    const otros = argumentosPrimeraConfiguracion();
    expect(manual.filter((a) => a !== ORGANIZACION)).toEqual(
      otros.filter((a) => a !== ORGANIZACION_DE_PRUEBA),
    );
    expect(manual).toHaveLength(otros.length);
  });

  it('el nombre del manual no lleva palabras prohibidas; el de omisión sí (por eso se cambia)', () => {
    expect(buscarPalabrasProhibidas(ORGANIZACION)).toEqual([]);
    expect(buscarPalabrasProhibidas(ORGANIZACION_DE_PRUEBA)).not.toEqual([]);
  });
});
