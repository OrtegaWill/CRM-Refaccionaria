import { inject } from '@angular/core';
import { RefSuperposicion, SuperposicionServicio } from '@ui';
import { confirmar } from '../administracion/compartido/confirmacion';
import { PREGUNTA_DE_DESCARTE } from './captura-sesion';

/** Texto de la pregunta al cerrar una solicitud de la que no se sabe si quedó registrada. */
const PREGUNTA_SIN_RESPUESTA = {
  titulo: 'Solicitud sin respuesta',
  mensaje:
    'La solicitud puede haber quedado registrada. Si cierras ya no se puede reintentar la misma: antes de capturarla otra vez, revisa la lista. ¿Cerrar de todos modos?',
  textoConfirmar: 'Cerrar sin confirmar',
  destructiva: true,
} as const;

/**
 * Cierre del panel de una solicitud (ajuste o traspaso; IT-162, H2): mientras se envía no se cierra; sin respuesta, avisa
 * que pudo registrarse; con líneas capturadas, pregunta como cualquier captura. Debe llamarse en el constructor.
 */
export function guardarCierreDeSolicitud<R>(
  ref: RefSuperposicion<R>,
  estado: { enviando: () => boolean; porConfirmar: () => boolean; hayCaptura: () => boolean },
): void {
  const superposicion = inject(SuperposicionServicio);
  ref.guardia = () => {
    if (estado.enviando()) return false;
    if (estado.porConfirmar()) return confirmar(superposicion, PREGUNTA_SIN_RESPUESTA);
    return estado.hayCaptura() ? confirmar(superposicion, PREGUNTA_DE_DESCARTE) : true;
  };
}
