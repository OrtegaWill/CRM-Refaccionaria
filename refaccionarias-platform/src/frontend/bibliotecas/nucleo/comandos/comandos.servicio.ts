import { Injectable, signal } from '@angular/core';

/** Un comando de la paleta (Ctrl K). */
export interface Comando {
  /** Identificador estable, por ejemplo `ir.ventas` o `sesion.bloquear`. */
  readonly id: string;
  readonly titulo: string;
  /** Grupo que se muestra junto al título («Ir a», «Sesión»…). */
  readonly grupo?: string;
  /** Atajo que ya tiene, solo informativo. */
  readonly atajo?: string;
  readonly ejecutar: () => void;
}

/** Quita mayúsculas y acentos para comparar lo que escribe el usuario con los títulos. */
export function simplificar(texto: string): string {
  return texto.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase().trim();
}

/** Registro de comandos de la paleta. Cada pantalla suma los suyos y los quita al salir. */
@Injectable({ providedIn: 'root' })
export class ComandosServicio {
  private readonly _comandos = signal<readonly Comando[]>([]);
  readonly comandos = this._comandos.asReadonly();

  /** Registra comandos y devuelve la función que los quita. Un `id` repetido sustituye al anterior. */
  registrar(...nuevos: Comando[]): () => void {
    const ids = new Set(nuevos.map((c) => c.id));
    this._comandos.update((c) => [...c.filter((x) => !ids.has(x.id)), ...nuevos]);
    return () => this._comandos.update((c) => c.filter((x) => !nuevos.includes(x)));
  }

  /** Los comandos cuyo título o grupo contienen todas las palabras escritas. */
  filtrar(texto: string): readonly Comando[] {
    const palabras = simplificar(texto).split(/\s+/).filter(Boolean);
    return this._comandos().filter((c) => {
      const base = simplificar(`${c.grupo ?? ''} ${c.titulo}`);
      return palabras.every((p) => base.includes(p));
    });
  }

  /** Ejecuta el comando con ese `id`; devuelve `false` si ya no existe. */
  ejecutar(id: string): boolean {
    const comando = this._comandos().find((c) => c.id === id);
    comando?.ejecutar();
    return comando !== undefined;
  }
}
