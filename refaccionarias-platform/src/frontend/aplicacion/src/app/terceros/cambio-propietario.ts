import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import type {
  CambioDePropietarioHecho,
  DatosDeCambioDePropietario,
  ErrorDeApi,
  ResultadoApi,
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
  SuperposicionServicio,
} from '@ui';
import { Busqueda, OpcionSelector, Selector } from '@ui/pesados';
import { operacionEnDialogo } from '@ui/superposicion/operacion-en-dialogo';
import { confirmar } from '../administracion/compartido/confirmacion';
import { PERMISOS_TER } from '../ter-cat/permisos';

export interface DatosDeCambioPropietario {
  readonly unidad: Unidad;
}

/**
 * Cambio de propietario de una unidad activa (IT-633; SPEC-TER-001 §6.4, BR-TER-004, US-TER-006). Pide confirmación con
 * ambos nombres. Una respuesta perdida se reintenta igual y con la misma clave; un 409 de versión relee la unidad y no
 * reenvía. Los rechazos dejan lo capturado. Buscar al cliente pide además `ter.tercero.consultar`.
 */
@Component({
  selector: 'app-cambio-propietario',
  imports: [Aviso, Boton, Busqueda, Campo, Selector],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      <p class="texto" data-actual>
        Propietario actual: <strong>{{ unidad().propietarioActual.nombre }}</strong>
      </p>
      @if (aviso(); as a) {
        <ui-aviso tono="advertencia" data-aviso>{{ a }}</ui-aviso>
      }
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      @if (envio.porConfirmar()) {
        <ui-aviso tono="advertencia" data-por-confirmar>
          No sabemos si el cambio se guardó. Reintente: se envía lo mismo y no se aplica dos veces.
        </ui-aviso>
      }
      @if (!puedeBuscar) {
        <ui-aviso tono="advertencia" data-sin-permiso>
          Para buscar al cliente nuevo le falta el permiso ter.tercero.consultar.
        </ui-aviso>
      } @else {
        <ui-busqueda
          etiqueta="Buscar al cliente nuevo"
          marcador="Nombre, identificador fiscal o teléfono del cliente"
          [deshabilitado]="congelado()"
          (buscar)="buscarCliente($event)"
          (accion)="buscarCliente($event)"
        />
        <ui-selector
          etiqueta="Cliente nuevo"
          marcador="Elija un cliente"
          [opciones]="clientes()"
          [deshabilitado]="congelado()"
          [(valor)]="clienteId"
          [error]="errorCliente()"
        />
        <ui-campo etiqueta="Motivo (opcional)" [(valor)]="motivo" [deshabilitado]="congelado()" />
      }
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.intentarCerrar(false)">
          Cancelar
        </button>
        @if (porReleer()) {
          <button uiBoton type="button" data-releer (click)="releerUnidad()">Volver a leer</button>
        }
        @if (puedeBuscar) {
          <button
            uiBoton
            type="submit"
            variante="primario"
            [disabled]="ocupado() || porReleer() || deBaja()"
          >
            {{ envio.porConfirmar() ? 'Reintentar' : 'Cambiar propietario' }}
          </button>
        }
      </div>
    </form>
  `,
  styleUrl: '../administracion/compartido/estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CambioPropietario {
  private readonly api = inject(TercerosServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeCambioPropietario;

  protected readonly puedeBuscar = tienePermiso(
    inject(SesionServicio).permisos(),
    PERMISOS_TER.consultar,
  );
  protected readonly unidad = signal<Unidad>(this.datos.unidad);
  protected readonly deBaja = computed(() => this.unidad().estado !== 'activa');
  protected readonly clientes = signal<OpcionSelector[]>([]);
  protected readonly clienteId = signal<string | null>(null);
  protected readonly motivo = signal('');
  protected readonly errorCliente = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly aviso = signal<string | null>(null);
  /** La unidad cambió y no se pudo releer: no se envía sobre lo viejo. */
  protected readonly porReleer = signal(false);
  private readonly confirmando = signal(false);
  private consulta = 0;

  protected readonly envio = new EnvioCongelado<null, ResultadoApi<CambioDePropietarioHecho>>();
  private readonly operacion = operacionEnDialogo(this.ref, {
    confirmarCierre: () =>
      confirmar(this.superposicion, {
        titulo: 'Operación sin confirmar',
        mensaje:
          'El propietario pudo quedar cambiado. Si cierra, revise la lista antes de repetirlo.',
        textoConfirmar: 'Cerrar sin confirmar',
      }),
    sinRespuesta: () => this.envio.porConfirmar(),
  });
  protected readonly ocupado = computed(() => this.confirmando() || this.operacion.enVuelo());
  protected readonly congelado = computed(
    () => this.envio.porConfirmar() || this.operacion.enVuelo(),
  );

  protected async buscarCliente(q: string): Promise<void> {
    const mia = ++this.consulta;
    const r = await this.api.listarTerceros({
      pagina: 1,
      tamano: 20,
      q: q.trim() || undefined,
      rol: 'cliente',
    });
    if (mia !== this.consulta || this.congelado()) return;
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.clientes.set(r.valor.datos.map((t) => ({ valor: t.id, etiqueta: t.nombre })));
    if (!r.valor.datos.some((t) => t.id === this.clienteId())) this.clienteId.set(null);
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado() || this.porReleer() || this.deBaja()) return;
    const reintento = this.envio.porConfirmar();
    let cuerpo: DatosDeCambioDePropietario | null = null;
    if (!reintento) {
      const nuevo = this.clientes().find((c) => c.valor === this.clienteId());
      this.errorCliente.set(nuevo ? null : 'Elija al cliente nuevo.');
      if (!nuevo) return;
      const u = this.unidad();
      this.confirmando.set(true);
      const si = await confirmar(this.superposicion, {
        titulo: 'Cambiar propietario',
        mensaje: `¿Cambiar el propietario de la unidad ${u.identificador} de ${u.propietarioActual.nombre} a ${nuevo.etiqueta}?`,
        textoConfirmar: 'Confirmar cambio',
      });
      this.confirmando.set(false);
      if (!si || this.ref.cerrada) return;
      const motivo = this.motivo().trim();
      cuerpo = {
        nuevoPropietarioId: nuevo.valor,
        ...(motivo ? { motivo } : {}),
        version: u.version,
      };
    }
    this.error.set(null);
    this.aviso.set(null);
    const id = this.unidad().id;
    const nuevo = cuerpo;
    const e = await this.operacion.enviar(() =>
      nuevo
        ? this.envio.enviar(null, (k) => this.api.cambiarPropietario(id, nuevo, k))
        : this.envio.reintentar(),
    );
    if (!e) return;
    if (this.operacion.soltada()) {
      this.notificaciones.mostrar(
        e.destino === 'aplicado'
          ? 'El cambio de propietario que usted cerr� sí quedó guardado.'
          : 'Revise la lista: no sabemos si el cambio de propietario quedó guardado.',
      );
      return;
    }
    // Terminó la sesión: no se hace ni se avisa nada (IT-029).
    if (this.ref.cerrada) return;
    if (e.resultado.ok) {
      this.notificaciones.mostrar('Propietario cambiado');
      this.ref.cerrar(true);
      return;
    }
    this.error.set(e.resultado.error);
    if (e.resultado.error.codigo === 'core.version_obsoleta') await this.releerUnidad();
  }

  /** Tras un 409: se lee lo vigente y la persona decide; nunca se reenvía solo. */
  protected async releerUnidad(): Promise<void> {
    this.porReleer.set(true);
    const r = await this.api.obtenerUnidad(this.unidad().id);
    if (this.ref.cerrada) return;
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.unidad.set(r.valor);
    this.porReleer.set(false);
    this.error.set(null);
    this.aviso.set(
      r.valor.estado === 'activa'
        ? `Otra persona cambió la unidad. El propietario vigente es ${r.valor.propietarioActual.nombre}. Revise antes de confirmar.`
        : `La unidad está dada de baja y su propietario es ${r.valor.propietarioActual.nombre}. No se puede cambiar.`,
    );
  }
}
