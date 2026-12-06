import { Signal, computed, signal } from '@angular/core';
import { RefSuperposicion } from './superposicion.tipos';

export interface OpcionesOperacionEnDialogo {
  /** Pregunta si se cierra sin saber si quedó guardado; `true` cierra. El texto es de la pantalla. */
  confirmarCierre: () => boolean | Promise<boolean>;
  /** Hay un envío ya contestado sin decir si se aplicó (por ejemplo, `EnvioCongelado.porConfirmar`). */
  sinRespuesta?: () => boolean;
  /** Cierre sin envío pendiente: por ejemplo, preguntar por la captura sin guardar. */
  alDescartar?: () => boolean | Promise<boolean>;
}

export interface OperacionEnDialogo {
  readonly enVuelo: Signal<boolean>;
  /**
   * La persona confirmó cerrar con la escritura en vuelo: la respuesta que llegue solo se avisa. Es falso si después
   * terminó la sesión (`cerrarTodo`): ahí, con `ref.cerrada`, no se hace ni se avisa nada (IT-029).
   */
  soltada(): boolean;
  /**
   * Hace la escritura (o su reintento). Con otra en vuelo no sale y devuelve `null`. Si el diálogo ya se cerró cuando
   * responde o falla, la lista de quien abrió se vuelve a leer (`releer`).
   */
  enviar<T>(escritura: () => Promise<T>): Promise<T | null>;
}

/**
 * Cierre de un panel o diálogo que escribe (IT-365; diseno-interfaz.md §9). Con la escritura en vuelo o sin respuesta,
 * Esc, la X, el fondo y `intentarCerrar` solo cierran tras confirmar. Fija la `guardia` de `ref`: se llama una vez, en
 * el constructor del contenido, y nada más la reemplaza. La relectura la declara quien abre, en `releer`.
 */
export function operacionEnDialogo<R>(
  ref: RefSuperposicion<R>,
  opciones: OpcionesOperacionEnDialogo,
): OperacionEnDialogo {
  const pendiente = signal(false);
  let soltada = false;
  let preguntando = false;

  ref.guardia = async () => {
    if (!pendiente() && !opciones.sinRespuesta?.()) return opciones.alDescartar?.() ?? true;
    if (preguntando) return false;
    preguntando = true;
    try {
      // Si la respuesta llegó mientras se preguntaba y el contenido ya cerró, no queda nada que soltar.
      if ((await opciones.confirmarCierre()) && !ref.cerrada) {
        soltada = pendiente();
        ref.cerrar();
      }
    } finally {
      preguntando = false;
    }
    return false;
  };

  return {
    enVuelo: computed(() => pendiente()),
    soltada: () => soltada && ref.vigente(),
    async enviar<T>(escritura: () => Promise<T>): Promise<T | null> {
      if (pendiente()) return null;
      pendiente.set(true);
      try {
        return await escritura();
      } finally {
        pendiente.set(false);
        // La lectura que se hizo al cerrar pudo adelantarse a la escritura.
        if (ref.cerrada) ref.releer();
      }
    },
  };
}
