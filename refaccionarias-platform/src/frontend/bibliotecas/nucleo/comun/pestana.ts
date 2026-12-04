import { uuidV7 } from './identificadores';

/**
 * Identidad de esta pestaña del navegador (IT-033, revisión ciclo 2): quién es «el dueño» de un cobro en curso.
 *
 * - **Recargar la misma pestaña conserva el dueño**: el identificador vive en la memoria de sesión de la pestaña, que
 *   sobrevive a la recarga. Así el cobro propio se recupera al instante, sin decir «otra pestaña».
 * - **Una pestaña duplicada no hereda el dueño**: el navegador copia esa memoria al duplicar, así que el identificador solo se
 *   reutiliza si nadie más lo tiene vivo. Con Web Locks, vivo es «hay alguien sosteniendo el candado del dueño»; sin ellos,
 *   una marca de vida que cada pestaña borra al descargarse (`pagehide`) y refresca mientras vive.
 * - **Con Web Locks, la vida la dice el candado, no el reloj**: un navegador que limita los temporizadores de una pestaña en
 *   segundo plano a uno por minuto no la hace parecer muerta (`vivaDe`).
 *
 * Solo guarda el identificador aleatorio de la pestaña: ningún dato de negocio ni de la persona.
 */

export interface AlmacenLike {
  getItem(k: string): string | null;
  setItem(k: string, v: string): void;
  removeItem(k: string): void;
}

export interface CandadosLike {
  request(
    nombre: string,
    opciones: { ifAvailable: true },
    cuando: (candado: unknown) => Promise<unknown> | undefined,
  ): Promise<unknown>;
  query(): Promise<{ held?: readonly { name?: string }[] }>;
}

export interface DependenciasDePestana {
  /** Memoria de sesión de la pestaña (se copia al duplicarla). */
  readonly sesion: AlmacenLike | null;
  /** Memoria compartida entre pestañas: solo la marca de vida cuando no hay Web Locks. */
  readonly compartido: AlmacenLike | null;
  readonly candados: CandadosLike | null;
  readonly ahora: () => number;
  readonly nuevoId: () => string;
  /** Registra lo que se hace al descargarse la pestaña (`pagehide`). */
  readonly alDescargar: (f: () => void) => void;
  /** Cada cuánto refresca la marca de vida sin candados. */
  readonly intervaloMs?: number;
}

export interface Pestana {
  /** El dueño de esta pestaña. Puede cambiar una sola vez, al arrancar, si resulta ser un duplicado. */
  dueno(): string;
  /** Se resuelve cuando ya se sabe si el dueño heredado era de otra pestaña viva. */
  readonly lista: Promise<void>;
  /** ¿Sigue viva la pestaña de ese dueño? `null` si no hay forma de saberlo más que por el reloj. */
  vivaDe(dueno: string): Promise<boolean | null>;
}

const CLAVE_ID = 'pestana.id';
const PREFIJO_CANDADO = 'pos-pestana-';
const PREFIJO_MARCA = 'pestana.viva.';
/** Una marca de vida sin refrescar por más de esto es de una pestaña que murió sin despedirse. */
const VIGENCIA_DE_LA_MARCA_MS = 180_000;

export function crearPestana(d: DependenciasDePestana): Pestana {
  let id = leerId(d) ?? d.nuevoId();
  guardarId(d, id);

  const sostener = (nombre: string): Promise<boolean> =>
    new Promise((resolver) => {
      void d.candados?.request(nombre, { ifAvailable: true }, (candado) => {
        resolver(candado !== null && candado !== undefined);
        // Con el candado, se sostiene mientras la pestaña viva: al morir, el navegador lo suelta.
        return candado ? new Promise<never>(() => undefined) : undefined;
      });
    });

  const marcar = () => d.compartido?.setItem(PREFIJO_MARCA + id, String(d.ahora()));

  /** Un refresco que falla (almacenamiento lleno) no deja un error sin atrapar cada vez: se vuelve a intentar al siguiente. */
  const refrescar = () => {
    try {
      marcar();
    } catch {
      // La marca anterior sigue ahí y envejece.
    }
  };

  const lista = (async () => {
    if (d.candados) {
      if (!(await sostener(PREFIJO_CANDADO + id))) {
        // Alguien más vivo tiene este dueño: somos una pestaña duplicada y necesitamos el nuestro.
        id = d.nuevoId();
        guardarId(d, id);
        await sostener(PREFIJO_CANDADO + id);
      }
      return;
    }
    const previa = Number(d.compartido?.getItem(PREFIJO_MARCA + id));
    if (Number.isFinite(previa) && previa > 0 && d.ahora() - previa < VIGENCIA_DE_LA_MARCA_MS) {
      // La marca está fresca: la pestaña original no se despidió, así que sigue viva y esta es un duplicado.
      id = d.nuevoId();
      guardarId(d, id);
    }
    // Si la PRIMERA marca no se puede escribir, `lista` se rechaza a propósito: sin marca, una duplicada no sabría que
    // esta pestaña vive, y quien espera `lista` antes de enviar no debe seguir.
    marcar();
    // Mientras viva se refresca; al descargarse (recargar, cerrar) se borra para que la siguiente reutilice el dueño.
    const intervalo = setInterval(refrescar, d.intervaloMs ?? 5000);
    d.alDescargar(() => {
      clearInterval(intervalo);
      d.compartido?.removeItem(PREFIJO_MARCA + id);
    });
  })();
  // Quien solo pide `dueno()` no espera `lista`: su rechazo no queda sin atrapar. Quien sí la espera lo sigue recibiendo.
  lista.catch(() => undefined);

  return {
    dueno: () => id,
    lista,
    async vivaDe(dueno) {
      if (!d.candados) return null;
      try {
        const q = await d.candados.query();
        return (q.held ?? []).some((h) => h.name === PREFIJO_CANDADO + dueno);
      } catch {
        return null;
      }
    },
  };
}

function leerId(d: DependenciasDePestana): string | null {
  try {
    const v = d.sesion?.getItem(CLAVE_ID);
    return typeof v === 'string' && v.length > 0 && v.length <= 64 ? v : null;
  } catch {
    return null;
  }
}

function guardarId(d: DependenciasDePestana, id: string): void {
  try {
    d.sesion?.setItem(CLAVE_ID, id);
  } catch {
    // Sin memoria de sesión, cada recarga es un dueño nuevo: sus cobros se recuperan al vencer el latido.
  }
}

export const nuevoIdDePestana = uuidV7;
