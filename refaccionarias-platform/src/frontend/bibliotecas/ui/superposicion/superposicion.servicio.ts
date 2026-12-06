import { Dialog, DialogRef } from '@angular/cdk/dialog';
import { ComponentType, Overlay } from '@angular/cdk/overlay';
import { Injectable, TemplateRef, inject } from '@angular/core';
import { of } from 'rxjs';
import { ContenidoSuperposicion } from './contenido-superposicion';
import {
  CONFIG_SUPERPOSICION,
  ConfigInterna,
  ContextoSuperposicion,
  DATOS_SUPERPOSICION,
  OpcionesSuperposicion,
  RefSuperposicion,
} from './superposicion.tipos';

let siguiente = 0;

/**
 * Abre paneles laterales y diálogos sobre el overlay del CDK (diseno-interfaz.md §4 y §9). Atrapan
 * el foco, se cierran con Esc y devuelven el foco al elemento que los abrió. La pantalla de fondo
 * se conserva. Sin lógica de negocio: recibe un componente o una plantilla.
 *
 * Ejemplo: `this.superposicion.abrirPanel(FichaDetalle, { titulo: 'Detalle', datos: id })`.
 */
@Injectable({ providedIn: 'root' })
export class SuperposicionServicio {
  private readonly dialogo = inject(Dialog);
  private readonly overlay = inject(Overlay);

  /** Panel a la derecha, de alto completo. */
  abrirPanel<R = unknown, D = unknown>(
    contenido: ComponentType<unknown> | TemplateRef<ContextoSuperposicion<D, R>>,
    opciones: OpcionesSuperposicion<D>,
  ): RefSuperposicion<R> {
    return this.abrir('panel', contenido, opciones);
  }

  /** Diálogo centrado. */
  abrirDialogo<R = unknown, D = unknown>(
    contenido: ComponentType<unknown> | TemplateRef<ContextoSuperposicion<D, R>>,
    opciones: OpcionesSuperposicion<D>,
  ): RefSuperposicion<R> {
    return this.abrir('dialogo', contenido, opciones);
  }

  /** Cambia con cada `cerrarTodo`: lo abierto antes deja de estar vigente y ya no relee, su sesión pudo terminar. */
  private vuelta = 0;

  /** Cierra todo lo abierto (por ejemplo, al cerrar la sesión). */
  cerrarTodo(): void {
    this.vuelta++;
    this.dialogo.closeAll();
  }

  private bloqueado = false;

  /**
   * Con `true` no se abre nada: lo que se pida (por ejemplo, la respuesta tardía de una petición de la sesión que ya
   * terminó) recibe una referencia ya cerrada, que emite `undefined` como si se hubiera cancelado (IT-029).
   */
  bloquear(valor: boolean): void {
    this.bloqueado = valor;
  }

  private abrir<R, D>(
    tipo: 'panel' | 'dialogo',
    contenido: ComponentType<unknown> | TemplateRef<ContextoSuperposicion<D, R>>,
    opciones: OpcionesSuperposicion<D>,
  ): RefSuperposicion<R> {
    if (this.bloqueado) {
      return new RefSuperposicion<R>({
        closed: of(undefined),
        close: () => undefined,
      } as unknown as DialogRef<R, unknown>);
    }
    const idTitulo = `ui-superposicion-titulo-${siguiente++}`;
    const cerrarConFondo = opciones.cerrarConFondo ?? tipo === 'panel';
    const ancho =
      opciones.ancho === 'amplio' ? 'calc(var(--panel-width) * 1.5)' : 'var(--panel-width)';
    let ref!: RefSuperposicion<R>;
    const vuelta = this.vuelta;
    const vigente = () => vuelta === this.vuelta;
    const releer = () => {
      if (vigente()) opciones.releer?.();
    };

    const dialogRef = this.dialogo.open(ContenidoSuperposicion, {
      width: ancho,
      ...(tipo === 'panel'
        ? {
            positionStrategy: this.overlay.position().global().right('0').top('0'),
            height: '100%',
            maxWidth: '100vw',
          }
        : { maxWidth: 'calc(100vw - var(--space-8))' }),
      role: tipo === 'dialogo' ? (opciones.rol ?? 'dialog') : 'dialog',
      hasBackdrop: true,
      backdropClass: 'ui-fondo',
      panelClass: tipo === 'panel' ? 'ui-panel-lateral' : 'ui-dialogo',
      ariaModal: true,
      ariaLabelledBy: idTitulo,
      // El foco inicial lo pone el contenedor (primer control del cuerpo); el CDK solo lo respeta.
      autoFocus: 'dialog',
      restoreFocus: true,
      // Esc y el fondo se atienden abajo, para que el fondo sea configurable sin perder Esc.
      disableClose: true,
      providers: (d) => {
        ref = new RefSuperposicion<R>(d as DialogRef<R, unknown>, releer, vigente);
        const interna: ConfigInterna = {
          tipo,
          titulo: opciones.titulo,
          idTitulo,
          contenido: contenido as ConfigInterna['contenido'],
          datos: opciones.datos,
          ref: ref as RefSuperposicion,
        };
        return [
          { provide: CONFIG_SUPERPOSICION, useValue: interna },
          { provide: RefSuperposicion, useValue: ref },
          { provide: DATOS_SUPERPOSICION, useValue: opciones.datos },
        ];
      },
    });

    dialogRef.keydownEvents.subscribe((evento) => {
      if (evento.key === 'Escape' && !evento.altKey && !evento.ctrlKey && !evento.metaKey) {
        evento.preventDefault();
        void ref.intentarCerrar();
      }
    });
    dialogRef.backdropClick.subscribe(() => {
      if (cerrarConFondo) void ref.intentarCerrar();
    });
    return ref;
  }
}
