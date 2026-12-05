import { Injectable, computed, effect, inject, signal, untracked } from '@angular/core';
import { CapturaServicio } from '../captura/captura.servicio';
import { SesionServicio } from '../sesion/sesion.servicio';
import type { ContextoDeBusqueda } from './cotizaciones.tipos';

/** Un concepto que otra pantalla entrega para armar un ticket: sin precio, existencia ni cantidad (los pone la venta). */
export interface LineaDeEntrada {
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
}

interface Contenido {
  readonly dueno: string | null;
  readonly lineas: readonly LineaDeEntrada[];
  readonly contexto: ContextoDeBusqueda | null;
}

const VACIO: Contenido = { dueno: null, lineas: [], contexto: null };

/**
 * Entrada de ticket (SPEC-VEN-002 §14.5): lo que otra pantalla reúne para armar un ticket nuevo en la venta. Vive **solo en
 * memoria** (ni dirección ni almacenamiento del navegador), es de quien lo reunió: se borra al salir la sesión o entrar otra
 * persona (si la sesión solo venció o está bloqueada, se conserva), y el cierre de sesión pregunta si tiene algo. A lo sumo
 * un contexto, y nunca se reemplaza sin que quien llama lo pida.
 */
@Injectable({ providedIn: 'root' })
export class EntradaDeTicket {
  private readonly sesion = inject(SesionServicio);
  private readonly contenido = signal<Contenido>(VACIO);

  /** Lo que hay, solo si es de la persona que tiene la sesión: aunque el borrado aún no haya corrido, a otra no se le da. */
  private readonly vigente = computed(() => {
    const c = this.contenido();
    return this.esDeOtro(c) ? VACIO : c;
  });
  readonly lineas = computed(() => this.vigente().lineas);
  readonly contexto = computed(() => this.vigente().contexto);
  readonly hay = computed(() => this.lineas().length > 0);

  constructor() {
    inject(CapturaServicio).registrar(() => this.hay());
    effect(() => {
      const otro = this.esDeOtro(this.contenido());
      if (otro) untracked(() => this.vaciar());
    });
  }

  /** ¿Hay ya un contexto distinto del que se quiere poner? */
  tieneOtroContexto(c: ContextoDeBusqueda): boolean {
    const actual = this.contexto();
    return actual !== null && (actual.tipo !== c.tipo || actual.id !== c.id);
  }

  /**
   * Agrega un concepto. Sin contexto, el que hubiera se queda. Con un contexto distinto del que hay no agrega nada y
   * devuelve `false`, salvo que se pida reemplazarlo (lo juntado se conserva).
   */
  agregar(
    linea: LineaDeEntrada,
    contexto: ContextoDeBusqueda | null,
    reemplazarContexto = false,
  ): boolean {
    const usuario = this.sesion.usuario();
    if (usuario === null) return false;
    if (contexto && this.tieneOtroContexto(contexto) && !reemplazarContexto) return false;
    const antes = this.vigente();
    const { conceptoId, codigo, nombre } = linea;
    this.contenido.set({
      dueno: usuario,
      lineas: [...antes.lineas, { conceptoId, codigo, nombre }],
      contexto: contexto ?? antes.contexto,
    });
    return true;
  }

  vaciar(): void {
    this.contenido.set(VACIO);
  }

  private esDeOtro(c: Contenido): boolean {
    if (c.dueno === null) return false;
    const estado = this.sesion.estado();
    const usuario = this.sesion.usuario();
    if (estado === 'sin-sesion' || estado === 'terminal-no-autorizada') return true;
    return usuario !== null && usuario !== c.dueno;
  }
}
