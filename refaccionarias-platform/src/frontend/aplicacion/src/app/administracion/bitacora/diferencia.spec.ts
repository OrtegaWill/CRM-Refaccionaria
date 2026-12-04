import { describe, expect, it } from 'vitest';
import { calcularDiferencia, textoDeValorDeBitacora } from './diferencia';

describe('Diferencia de la bitácora (IT-020, alcance 4)', () => {
  it('marca campos modificados, agregados y quitados, en orden', () => {
    expect(
      calcularDiferencia(
        { precio: 10, nombre: 'A', viejo: true },
        { precio: 12, nombre: 'A', nuevo: 1 },
      ),
    ).toEqual([
      { campo: 'nombre', antes: 'A', despues: 'A', cambio: 'modificado' },
      { campo: 'nuevo', antes: '—', despues: '1', cambio: 'agregado' },
      { campo: 'precio', antes: '10', despues: '12', cambio: 'modificado' },
      { campo: 'viejo', antes: 'true', despues: '—', cambio: 'quitado' },
    ]);
  });

  it('sin valores, no hay filas; null se muestra como null', () => {
    expect(calcularDiferencia(null, undefined)).toEqual([]);
    expect(calcularDiferencia({ a: null }, { a: { x: 1 } })[0]).toMatchObject({
      antes: 'null',
      despues: '{"x":1}',
    });
  });
});

describe('SPEC-CORE-002 CP-CORE-59: un costo oculto por el servidor', () => {
  it('se muestra como oculto y no como un valor capturado', () => {
    expect(textoDeValorDeBitacora('[oculto]')).toBe('Oculto (requiere permiso)');
  });
});
