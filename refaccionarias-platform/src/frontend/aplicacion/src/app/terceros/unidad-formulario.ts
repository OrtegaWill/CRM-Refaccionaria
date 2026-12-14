import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { IntentoLogico } from '@nucleo';
import type {
  CambioDeUnidad,
  DatosDeUnidadNueva,
  ErrorDeApi,
  MedidaDeUso,
  TipoDeUnidad,
  Unidad,
} from '@nucleo/terceros';
import { TercerosServicio } from '@nucleo/terceros';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { Busqueda, OpcionSegmentada, OpcionSelector, Segmentado, Selector } from '@ui/pesados';
import { aDecimal, sinVacio } from '../ter-cat/comun';

export interface DatosDeFormularioDeUnidad {
  readonly tipos: readonly TipoDeUnidad[];
  /** `null`: unidad nueva. */
  readonly unidad: Unidad | null;
}

const MEDIDAS: OpcionSegmentada<MedidaDeUso>[] = [
  { valor: 'kilometros', etiqueta: 'Kilómetros' },
  { valor: 'horas', etiqueta: 'Horas' },
];

/**
 * Alta y edición de una unidad (IT-024; SPEC-TER-001 §5.1). El propietario sale de un cliente (cualquier tercero
 * con rol de cliente, DEC-116 decisión 12) y solo se elige al crearla: cambiarlo es otra acción (IT-633). Un
 * identificador repetido muestra a quién pertenece la unidad (§8). Se cierra con `true` si algo cambió.
 */
@Component({
  selector: 'app-unidad-formulario',
  imports: [Aviso, Boton, Busqueda, Campo, Segmentado, Selector],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          @if (existente(); as x) {
            <span data-existente>
              La unidad ya existe a nombre de {{ x }}. Para pasarla a otro cliente usa «Cambiar
              propietario» en la lista de unidades.
            </span>
          }
        </ui-aviso>
      }
      @if (sinTipos) {
        <ui-aviso tono="advertencia" data-sin-tipos>
          Todavía no hay tipos de unidad activos y sin uno no se puede registrar una unidad.
          <button uiBoton type="button" data-crear-tipos (click)="crearTipos()">
            Crear tipos de unidad
          </button>
        </ui-aviso>
      }
      <ui-selector
        etiqueta="Tipo de unidad"
        [opciones]="opcionesTipo"
        [(valor)]="tipoUnidadId"
        [error]="errorTipo()"
      />
      <ui-campo etiqueta="Identificador" [(valor)]="identificador" [error]="errorIdentificador()" />
      <ui-campo etiqueta="Descripción" [(valor)]="descripcion" [error]="errorDescripcion()" />
      <ui-segmentado
        etiqueta="Medida de uso"
        [opciones]="medidas"
        [valor]="medidaUso()"
        (valorChange)="medidaUso.set($event)"
      />
      <ui-campo etiqueta="Lectura de uso" [(valor)]="lectura" [error]="errorLectura()" />
      @if (!datos.unidad) {
        <ui-busqueda
          etiqueta="Buscar al propietario"
          marcador="Nombre, identificador fiscal o teléfono del cliente"
          (buscar)="buscarPropietario($event)"
          (accion)="buscarPropietario($event)"
        />
        <ui-selector
          etiqueta="Propietario"
          marcador="Elige un cliente"
          [opciones]="propietarios()"
          [(valor)]="propietarioId"
          [error]="errorPropietario()"
        />
      }
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(false)">
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
          {{ datos.unidad ? 'Guardar cambios' : 'Crear unidad' }}
        </button>
      </div>
    </form>
  `,
  styleUrl: '../administracion/compartido/estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UnidadFormulario {
  private readonly api = inject(TercerosServicio);
  private readonly router = inject(Router);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeFormularioDeUnidad;
  private readonly intento = new IntentoLogico();
  private readonly u = this.datos.unidad;

  protected readonly medidas = MEDIDAS;
  protected readonly opcionesTipo: OpcionSelector[] = this.datos.tipos
    .filter((t) => t.activo !== false || t.id === this.u?.tipoUnidadId)
    .map((t) => ({ valor: t.id, etiqueta: t.nombre }));
  protected readonly sinTipos = this.opcionesTipo.length === 0;
  protected readonly tipoUnidadId = signal<string | null>(this.u?.tipoUnidadId ?? null);
  protected readonly identificador = signal(this.u?.identificador ?? '');
  protected readonly descripcion = signal(this.u?.descripcion ?? '');
  protected readonly medidaUso = signal<MedidaDeUso | null>(this.u?.medidaUso ?? null);
  protected readonly lectura = signal(this.u?.lecturaUso == null ? '' : String(this.u.lecturaUso));
  protected readonly propietarios = signal<OpcionSelector[]>([]);
  protected readonly propietarioId = signal<string | null>(null);
  protected readonly errorTipo = signal<string | null>(null);
  protected readonly errorIdentificador = signal<string | null>(null);
  protected readonly errorDescripcion = signal<string | null>(null);
  protected readonly errorLectura = signal<string | null>(null);
  protected readonly errorPropietario = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly existente = signal<string | null>(null);
  protected readonly ocupado = signal(false);

  /** Sin tipos no hay unidad posible: lleva a la pantalla donde se crean (IT-029, C1). */
  protected crearTipos(): void {
    this.ref.cerrar(false);
    void this.router.navigate(['/clientes', 'clasificaciones'], {
      queryParams: { vista: 'tipos' },
    });
  }

  protected async buscarPropietario(q: string): Promise<void> {
    const r = await this.api.listarTerceros({
      pagina: 1,
      tamano: 20,
      q: q.trim() || undefined,
      rol: 'cliente',
    });
    if (r.ok)
      this.propietarios.set(r.valor.datos.map((t) => ({ valor: t.id, etiqueta: t.nombre })));
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.error.set(null);
    this.existente.set(null);
    const tipo = this.tipoUnidadId();
    this.errorTipo.set(tipo ? null : 'Elige el tipo de unidad.');
    this.errorIdentificador.set(this.identificador().trim() ? null : 'Escribe el identificador.');
    this.errorDescripcion.set(this.descripcion().trim() ? null : 'Escribe la descripción.');
    const lectura = this.lectura().trim() === '' ? undefined : (aDecimal(this.lectura()) ?? NaN);
    this.errorLectura.set(Number.isNaN(lectura) ? 'La lectura debe ser un número.' : null);
    const propietario = this.propietarioId();
    this.errorPropietario.set(this.u || propietario ? null : 'Elige al propietario.');
    if (
      !tipo ||
      this.errorDescripcion() ||
      this.errorIdentificador() ||
      this.errorLectura() ||
      this.errorPropietario()
    )
      return;

    this.ocupado.set(true);
    let r;
    if (!this.u) {
      const cuerpo: DatosDeUnidadNueva = {
        tipoUnidadId: tipo,
        identificador: this.identificador().trim(),
        descripcion: this.descripcion().trim(),
        ...(this.medidaUso() ? { medidaUso: this.medidaUso() as MedidaDeUso } : {}),
        ...(lectura !== undefined ? { lecturaUso: lectura } : {}),
        propietarioId: propietario as string,
      };
      r = await this.intento.ejecutar(cuerpo, (k) => this.api.crearUnidad(cuerpo, k));
    } else {
      const u = this.u;
      const cuerpo: CambioDeUnidad = {
        ...(tipo !== u.tipoUnidadId ? { tipoUnidadId: tipo } : {}),
        ...(this.identificador().trim() !== u.identificador
          ? { identificador: this.identificador().trim() }
          : {}),
        ...(this.descripcion().trim() !== (u.descripcion ?? '')
          ? { descripcion: this.descripcion().trim() }
          : {}),
        ...(this.medidaUso() && this.medidaUso() !== u.medidaUso
          ? { medidaUso: this.medidaUso() as MedidaDeUso }
          : {}),
        ...(lectura !== undefined && lectura !== u.lecturaUso ? { lecturaUso: lectura } : {}),
        version: u.version,
      };
      r = await this.intento.ejecutar(cuerpo, (k) => this.api.editarUnidad(u.id, cuerpo, k));
    }
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      if (r.error.codigo === 'ter.unidad.identificador_repetido') {
        // El servidor manda `existente` junto al código; se acepta también dentro de `detalle`.
        const c = r.error.cuerpo as
          | {
              existente?: { propietarioActual?: { nombre?: string } };
              detalle?: { existente?: { propietarioActual?: { nombre?: string } } };
            }
          | undefined;
        const det = (c?.existente ?? c?.detalle?.existente)?.propietarioActual?.nombre;
        this.existente.set(sinVacio(det ?? '') ?? null);
      }
      return;
    }
    this.notificaciones.mostrar(this.u ? 'Unidad guardada' : 'Unidad creada');
    this.ref.cerrar(true);
  }
}
