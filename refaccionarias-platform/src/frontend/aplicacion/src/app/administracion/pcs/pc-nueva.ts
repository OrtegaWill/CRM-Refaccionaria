import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { TipoDispositivo } from '@nucleo';
import {
  Dispositivo,
  DispositivosServicio,
  ETIQUETA_TIPO_DISPOSITIVO,
  TIPOS_DE_DISPOSITIVO,
} from '@nucleo/dispositivo';
import { Aviso, Boton, Campo, NotificacionServicio, RefSuperposicion } from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';
import { guardarCierreConEnvio } from '../usuarios/usuario-nuevo';

const PREGUNTA_REGISTRO_EN_VUELO = {
  titulo: 'Registro sin respuesta',
  mensaje:
    'La PC puede quedar registrada. Antes de registrarla otra vez, vuelve a abrir la lista y revisa. ¿Cerrar de todos modos?',
  textoConfirmar: 'Cerrar sin confirmar',
  destructiva: true,
} as const;

/**
 * Registrar PC (IT-017, alcance 4; `POST /syn/dispositivos`): nombre y tipo. La PC queda `pendiente`
 * hasta que se active con su código. El nombre es único por sucursal: si el servidor lo rechaza, se dice.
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
      />
      <p class="texto">
        Después de registrarla, genera su código y escríbelo en esa computadora para activarla.
      </p>
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.intentarCerrar()">
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario" [disabled]="enviando()">
          Registrar PC
        </button>
      </div>
    </form>
  `,
  styleUrl: '../compartido/estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcNueva {
  private readonly api = inject(DispositivosServicio);
  protected readonly ref = inject<RefSuperposicion<Dispositivo>>(RefSuperposicion);

  protected readonly opciones: readonly OpcionSelector<TipoDispositivo>[] =
    TIPOS_DE_DISPOSITIVO.map((t) => ({ valor: t, etiqueta: ETIQUETA_TIPO_DISPOSITIVO[t] }));
  protected readonly nombre = signal('');
  protected readonly tipo = signal<TipoDispositivo | null>(null);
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
    this.errorNombre.set(this.nombre().trim() ? null : 'Escribe el nombre de la PC.');
    this.errorTipo.set(tipo ? null : 'Elige el tipo de PC.');
    if (this.errorNombre() || !tipo) return;

    this.enviando.set(true);
    const nombre = this.nombre().trim();
    const r = await this.api.registrar({ nombre, tipo });
    this.enviando.set(false);
    if (this.soltado()) {
      this.notificaciones.mostrar(
        r.ok
          ? `La PC ${nombre} sí quedó registrada. Genera su código para activarla.`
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
}
