import type { Entorno } from '@nucleo/configuracion/entorno';
import { tienePermiso } from '@nucleo/sesion/permisos';
import type { SeccionDeUnidad } from '../terceros/secciones-de-unidad';
import { PERMISOS_AUT } from './permisos';

/**
 * La sección «Vehículo» de la unidad del cliente (SPEC-AUT-001 §5.1, FR-AUT-011). AUT la conecta desde fuera: aparece
 * solo si la bandera `aut` está encendida y la sesión tiene `ter.unidad.administrar`. El panel se carga al abrirlo.
 */
export function seccionVehiculoDeUnidad(entorno: Pick<Entorno, 'banderas'>): SeccionDeUnidad {
  return {
    id: 'vehiculo',
    etiqueta: 'Vehículo',
    visible: (permisos) =>
      entorno.banderas?.aut === true && tienePermiso(permisos, PERMISOS_AUT.unidad),
    abrir: async (unidad, superposicion) => {
      const { VehiculoDeUnidadPanel } = await import('./vehiculo-de-unidad');
      superposicion.abrirPanel(VehiculoDeUnidadPanel, {
        titulo: `Vehículo de la unidad ${unidad.identificador}`,
        datos: { unidad },
      });
    },
  };
}
