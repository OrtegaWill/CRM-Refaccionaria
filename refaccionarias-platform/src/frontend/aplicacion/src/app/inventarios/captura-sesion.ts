import { DOCUMENT } from '@angular/common';
import {
  DestroyRef,
  Injector,
  effect,
  inject,
  runInInjectionContext,
  untracked,
} from '@angular/core';
import { CapturaServicio } from '@nucleo';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { RefSuperposicion, SuperposicionServicio } from '@ui';
import { confirmar } from '../administracion/compartido/confirmacion';

/**
 * Una captura sin guardar (conteo, recepción de traspaso, líneas de un ajuste) no pasa a la siguiente persona (IT-030,
 * DEC-088 a). Hace dos cosas: la registra en `CapturaServicio`, para que el cierre de sesión pregunte antes de perderla, y
 * la **borra** cuando la sesión sale o entra otra persona, aunque la pantalla siga viva. `hay` dice si hay algo capturado;
 * `limpiar` lo borra. Debe llamarse en el constructor de la pantalla.
 */
export function capturaDeLaSesion(hay: () => boolean, limpiar: () => void): void {
  const sesion = inject(SesionServicio);
  const quitar = inject(CapturaServicio).registrarDePantalla(hay);
  inject(DestroyRef).onDestroy(quitar);
  // Recargar o cerrar la pestaña con una captura a medias: el navegador pregunta.
  const ventana = inject(DOCUMENT).defaultView;
  const alDescargar = (e: BeforeUnloadEvent) => {
    if (!hay()) return;
    e.preventDefault();
    e.returnValue = '';
  };
  ventana?.addEventListener('beforeunload', alDescargar);
  inject(DestroyRef).onDestroy(() => ventana?.removeEventListener('beforeunload', alDescargar));
  const inicial = sesion.usuario();
  effect(() => {
    const estado = sesion.estado();
    const usuario = sesion.usuario();
    untracked(() => {
      const salio = estado === 'sin-sesion' || estado === 'terminal-no-autorizada';
      const otra = inicial !== null && usuario !== null && usuario !== inicial;
      if (salio || otra) limpiar();
    });
  });
}

/** Texto de la pregunta al descartar una captura a medias. */
export const PREGUNTA_DE_DESCARTE = {
  titulo: 'Captura sin guardar',
  mensaje: 'Hay una captura sin guardar. Si sales ahora se pierde. ¿Salir y descartarla?',
  textoConfirmar: 'Salir y descartar',
  destructiva: true,
} as const;

/**
 * Un panel con captura a medias pregunta antes de cerrarse por Esc, la X, el fondo o «Cancelar» (`intentarCerrar`). Debe
 * llamarse en el constructor del panel. Los cierres por haber terminado (`cerrar(resultado)`) no preguntan.
 */
export function guardarCierreDelPanel<R>(ref: RefSuperposicion<R>, hay: () => boolean): void {
  const superposicion = inject(SuperposicionServicio);
  ref.guardia = () => (hay() ? confirmar(superposicion, PREGUNTA_DE_DESCARTE) : true);
}

/**
 * Para `canDeactivate`: salir de la pantalla con una captura a medias pregunta, salvo que la sesión ya haya terminado. Lo
 * que no vive en la pantalla (una importación en curso, lo juntado para cotizar) no se descarta al salir y no se pregunta.
 */
export async function permitirSalida(injector: Injector): Promise<boolean> {
  return runInInjectionContext(injector, async () => {
    const estado = inject(SesionServicio).estado();
    if (estado === 'sin-sesion' || estado === 'terminal-no-autorizada') return true;
    if (!inject(CapturaServicio).hayEnPantalla()) return true;
    return confirmar(inject(SuperposicionServicio), PREGUNTA_DE_DESCARTE);
  });
}
