import { DestroyRef, effect, inject, untracked } from '@angular/core';
import { CapturaServicio } from '@nucleo';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';

/**
 * Una captura sin guardar (conteo, recepción de traspaso, líneas de un ajuste) no pasa a la siguiente persona (IT-030,
 * DEC-088 a). Hace dos cosas: la registra en `CapturaServicio`, para que el cierre de sesión pregunte antes de perderla, y
 * la **borra** cuando la sesión sale o entra otra persona, aunque la pantalla siga viva. `hay` dice si hay algo capturado;
 * `limpiar` lo borra. Debe llamarse en el constructor de la pantalla.
 */
export function capturaDeLaSesion(hay: () => boolean, limpiar: () => void): void {
  const sesion = inject(SesionServicio);
  const quitar = inject(CapturaServicio).registrar(hay);
  inject(DestroyRef).onDestroy(quitar);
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
