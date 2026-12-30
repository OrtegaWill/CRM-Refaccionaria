import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { TipoDispositivo } from '@nucleo';
import {
  Dispositivo,
  DispositivosEdicionServicio,
  DispositivosServicio,
  ETIQUETA_TIPO_DISPOSITIVO,
  TIPOS_DE_DISPOSITIVO,
  esTelefonoOTableta,
} from '@nucleo/dispositivo';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';
import { guardarCierreConEnvio } from '../usuarios/usuario-nuevo';

const PREGUNTA_REGISTRO_EN_VUELO = {
  titulo: 'Registro sin respuesta',
  mensaje:
    'La PC puede quedar registrada. Antes de registrarla otra vez, vuelva a abrir la lista y revise. ¿Cerrar de todos modos?',
  textoConfirmar: 'Cerrar sin confirmar',
  destructiva: true,
} as const;

/** Editar una PC (IT-851, tarea 6): se abre con la PC leída, para mandar su `version`. */
export interface DatosDeEdicionDePc {
  readonly pc: Dispositivo;
}

/** Resultado al editar: la PC guardada, o `releer` si otra persona la cambió antes (409). */
export type ResultadoDePcNueva = Dispositivo | 'releer';

export const MENSAJE_PC_CAMBIADA = 'Otra persona cambió la PC. Se volvió a leer la lista.';

/**
 * Registrar PC (IT-017, alcance 4; `POST /syn/dispositivos`): nombre y tipo. La PC queda `pendiente`
 * hasta que se active con su código. El nombre es único por sucursal: si el servidor lo rechaza, se dice.
 * Con `DatosDeEdicionDePc` es el mismo formulario para editar nombre y tipo (IT-851): `PATCH` con la `version` leída,
 * sin tocar la autorización.
 */
@Component({
  selector: 'app-pc-nueva',
  imports: [Aviso, Boton, Campo, Selector],
  template: `
    <form class="formulario" novalidate (submit)="registrar($event)">
      @if (error(); as texto) {
        <ui-aviso tono="peligro" data-error>{{ texto }}</ui-aviso>
      }
      <ui-campo etiqueta="Nombre de la PC" [(valor)]="nombre" [error]="errorNombre()" />
      <ui-selector
        etiqueta="Tipo de PC"
        [opciones]="opciones"
        [(valor)]="tipo"
        [error]="errorTipo()"
        [deshabilitado]="tipoFijo"
      />
      @if (tipoFijo) {
        <p class="texto" data-tipo-fijo>El tipo no se cambia en una PC ya autorizada.</p>
      }
      @if (!edicion) {
        <p class="texto" data-ayuda-alta>
          @if (esMovil()) {
            Después de registrarla, genere su código y escríbalo en la página
            <em>/autorizar-equipo</em> del teléfono o tableta.
          } @else {
            Después de registrarla, genere su código y escríbalo en esa computadora para activarla.
          }
        </p>
      }
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.intentarCerrar()">
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario" [disabled]="enviando()">
          {{ edicion ? 'Guardar' : 'Registrar PC' }}
        </button>
      </div>
    </form>
  `,
  styleUrl: '../compartido/estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcNueva {
  private readonly api = inject(DispositivosServicio);
  private readonly edicionApi = inject(DispositivosEdicionServicio);
  protected readonly ref = inject<RefSuperposicion<ResultadoDePcNueva>>(RefSuperposicion);
  protected readonly edicion =
    (inject(DATOS_SUPERPOSICION, { optional: true }) as DatosDeEdicionDePc | null)?.pc ?? null;

  protected readonly opciones: readonly OpcionSelector<TipoDispositivo>[] =
    TIPOS_DE_DISPOSITIVO.map((t) => ({ valor: t, etiqueta: ETIQUETA_TIPO_DISPOSITIVO[t] }));
  protected readonly nombre = signal(this.edicion?.nombre ?? '');
  protected readonly tipo = signal<TipoDispositivo | null>(this.edicion?.tipo ?? null);
  /** IT-1118 (D1): el servidor rechaza cambiar el tipo de una PC ya autorizada. */
  protected readonly tipoFijo = !!this.edicion?.activadaEn;
  protected readonly esMovil = computed(() => esTelefonoOTableta(this.tipo()));
  protected readonly enviando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly errorNombre = signal<string | null>(null);
  protected readonly errorTipo = signal<string | null>(null);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly soltado = guardarCierreConEnvio(this.ref, {
    enVuelo: () => this.enviando(),
    pregunta: PREGUNTA_REGISTRO_EN_VUELO,
  });

  protected async registrar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.enviando()) return;
    this.error.set(null);
    const tipo = this.tipo();
    this.errorNombre.set(this.nombre().trim() ? null : 'Escriba el nombre de la PC.');
    this.errorTipo.set(tipo ? null : 'Elija el tipo de PC.');
    if (this.errorNombre() || !tipo) return;

    this.enviando.set(true);
    const nombre = this.nombre().trim();
    if (this.edicion) {
      await this.guardarEdicion(this.edicion, nombre, tipo);
      return;
    }
    const r = await this.api.registrar({ nombre, tipo });
    this.enviando.set(false);
    if (this.soltado()) {
      this.notificaciones.mostrar(
        r.ok
          ? `La PC ${nombre} sí quedó registrada. Genere su código para activarla.`
          : `No hay confirmación de que se registrara la PC ${nombre}: ${r.error.mensaje}`,
      );
      return;
    }
    if (!r.ok) {
      this.error.set(r.error.mensaje);
      return;
    }
    this.ref.cerrar(r.valor);
  }

  private async guardarEdicion(
    pc: Dispositivo,
    nombre: string,
    tipo: TipoDispositivo,
  ): Promise<void> {
    const r = await this.edicionApi.editar(pc.id, { nombre, tipo, version: pc.version });
    this.enviando.set(false);
    if (r.ok) {
      this.ref.cerrar(r.valor);
      return;
    }
    if (r.error.recargar) {
      this.ref.cerrar('releer');
      return;
    }
    this.error.set(r.error.mensaje);
  }
}
