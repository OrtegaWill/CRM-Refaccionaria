import { Injectable } from '@angular/core';

/** Quien tiene algo capturado sin guardar: una función que lo dice en el momento de preguntar. */
export type FuenteDeCaptura = () => boolean;

/**
 * Registro de lo capturado y aún no guardado (IT-013; DEC-088 a). Cada pantalla con una captura en
 * curso (una venta, una orden, un formulario con cambios) registra una función que responde si
 * tiene algo; al cerrar la sesión, el cascarón pregunta aquí si hay algo que se perdería y pide
 * confirmación. No guarda lo capturado ni lo lee: solo sabe SI hay. Los datos viven en la pantalla.
 *
 * Salir de una pantalla es otra pregunta (IT-230): solo se pierde lo que vive en ella (`registrarDePantalla`). Lo que
 * sobrevive a la navegación (una importación en curso, lo juntado para cotizar) se registra con `registrar`.
 */
@Injectable({ providedIn: 'root' })
export class CapturaServicio {
  private readonly fuentes = new Set<FuenteDeCaptura>();
  private readonly dePantalla = new Set<FuenteDeCaptura>();
  private readonly sinRespuesta = new Set<FuenteDeCaptura>();

  /** Registra una fuente; devuelve la función que la quita (llamarla al destruir la pantalla). */
  registrar(fuente: FuenteDeCaptura): () => void {
    this.fuentes.add(fuente);
    return () => void this.fuentes.delete(fuente);
  }

  /** Como `registrar`, para lo que se pierde al salir de la pantalla que lo capturó. */
  registrarDePantalla(fuente: FuenteDeCaptura): () => void {
    const quitar = this.registrar(fuente);
    this.dePantalla.add(fuente);
    return () => {
      this.dePantalla.delete(fuente);
      quitar();
    };
  }

  /**
   * Quien envió un cambio del que no hay respuesta lo dice aquí, para que el cierre avise que pudo aplicarse (IT-346).
   * No cuenta como captura: para que además pregunte, se registra con `registrar` o `registrarDePantalla`.
   */
  registrarEnvioSinRespuesta(fuente: FuenteDeCaptura): () => void {
    this.sinRespuesta.add(fuente);
    return () => void this.sinRespuesta.delete(fuente);
  }

  /** `true` si hay un cambio enviado que pudo quedar aplicado. */
  hayEnvioSinRespuesta(): boolean {
    return alguna(this.sinRespuesta);
  }

  /** `true` si alguna fuente registrada dice que tiene captura. */
  hay(): boolean {
    return alguna(this.fuentes);
  }

  /** `true` si se perdería algo al salir de la pantalla actual. */
  hayEnPantalla(): boolean {
    return alguna(this.dePantalla);
  }
}

function alguna(fuentes: ReadonlySet<FuenteDeCaptura>): boolean {
  for (const fuente of fuentes) if (fuente()) return true;
  return false;
}
