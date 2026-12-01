import { Injectable } from '@angular/core';

/** Quien tiene algo capturado sin guardar: una función que lo dice en el momento de preguntar. */
export type FuenteDeCaptura = () => boolean;

/**
 * Registro de lo capturado y aún no guardado (IT-013; DEC-088 a). Cada pantalla con una captura en
 * curso (una venta, una orden, un formulario con cambios) registra una función que responde si
 * tiene algo; al cerrar la sesión, el cascarón pregunta aquí si hay algo que se perdería y pide
 * confirmación. No guarda lo capturado ni lo lee: solo sabe SI hay. Los datos viven en la pantalla.
 */
@Injectable({ providedIn: 'root' })
export class CapturaServicio {
  private readonly fuentes = new Set<FuenteDeCaptura>();

  /** Registra una fuente; devuelve la función que la quita (llamarla al destruir la pantalla). */
  registrar(fuente: FuenteDeCaptura): () => void {
    this.fuentes.add(fuente);
    return () => void this.fuentes.delete(fuente);
  }

  /** `true` si alguna fuente registrada dice que tiene captura. */
  hay(): boolean {
    for (const fuente of this.fuentes) if (fuente()) return true;
    return false;
  }
}
