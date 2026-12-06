import { describe, expect, it } from 'vitest';
import { archivosDe } from './archivos.mjs';

// IT-379 (IT-365, P-18): un panel o diálogo que escribe usa `operacionEnDialogo`; no arma su propia guardia. Estas son
// las asignaciones anteriores al control, por archivo. La lista solo baja: al adoptar el control, se quita la entrada.
const ANTERIORES = {
  'administracion/usuarios/usuario-nuevo.ts': 1,
  'autorizacion/dialogo-autorizacion.ts': 1,
  'catalogo/cambio-masivo.ts': 1,
  'credito/linea-formulario.ts': 1,
  'crm/panel-nueva-tarea.ts': 1,
  'inventarios/ajuste-formulario-envio.ts': 1,
  'inventarios/captura-sesion.ts': 1,
  'inventarios/movimiento-formulario.ts': 1,
  'terceros/contacto-formulario.ts': 1,
  'terceros/direccion-formulario.ts': 1,
  'ventas/anticipo-detalle.ts': 1,
  'ventas/cobro-dialogo.ts': 1,
  'ventas/dialogos-venta.ts': 1,
  'ventas/documentos.ts': 1,
  'ventas/saldo-favor-dialogo.ts': 1,
  'ventas/turno-dialogos.ts': 3,
};

const asignaciones = (texto) => texto.match(/\.guardia\s*=(?!=)/g)?.length ?? 0;

describe('Diálogos que escriben usan operacionEnDialogo (IT-379; IT-365, P-18)', () => {
  it('reconoce una asignación y no una comparación ni una lectura', () => {
    expect(asignaciones('this.ref.guardia = () => true;\nref.guardia=otra;')).toBe(2);
    expect(asignaciones('if (this.guardia === null) return this.ref.guardia();')).toBe(0);
  });

  it('nadie asigna una guardia propia fuera de las anteriores, y la lista no sobra', () => {
    const halladas = {};
    for (const a of archivosDe(['aplicacion/src/app'], ['.ts'])) {
      const n = asignaciones(a.texto);
      if (n) halladas[a.ruta.replace('aplicacion/src/app/', '')] = n;
    }
    expect(halladas).toEqual(ANTERIORES);
  });
});
