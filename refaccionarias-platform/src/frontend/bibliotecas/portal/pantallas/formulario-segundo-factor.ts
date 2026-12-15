import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  afterNextRender,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { Aviso } from '@ui/aviso/aviso';
import { Boton } from '@ui/boton/boton';
import { Campo } from '@ui/campo/campo';
import { PortalServicio } from '../portal.servicio';
import { SesionDelPortal } from '../sesion-del-portal';
import { ESTILOS_PORTAL } from './estilos';
import { enfocarPrimerError } from './foco';

/**
 * Formulario del segundo factor (SPEC-SYN-003 §8.3): código de la aplicación o código de recuperación. Lo usan la pantalla
 * de segundo factor y la confirmación que piden las acciones delicadas. El código no se conserva tras enviarlo.
 */
@Component({
  selector: 'app-portal-formulario-segundo-factor',
  imports: [Aviso, Boton, Campo],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: ESTILOS_PORTAL,
  template: `
    <form class="tarjeta" novalidate (submit)="enviar($event)" [attr.aria-labelledby]="idTitulo">
      <h2 [id]="idTitulo">{{ titulo() }}</h2>
      @if (error(); as texto) {
        <ui-aviso tono="peligro">{{ texto }}</ui-aviso>
      }
      @if (recuperacion()) {
        <ui-campo etiqueta="Código de recuperación" [(valor)]="codigo" [error]="errorCampo()" />
      } @else {
        <ui-campo
          etiqueta="Código de la aplicación"
          tipo="tel"
          [(valor)]="codigo"
          [error]="errorCampo()"
        />
      }
      <div class="acciones">
        <button
          uiBoton
          type="submit"
          variante="primario"
          [disabled]="enviando() || sesion.enEspera()"
        >
          {{ enviando() ? 'Confirmando…' : 'Confirmar' }}
        </button>
        <button uiBoton type="button" variante="fantasma" (click)="cambiarModo()">
          {{ recuperacion() ? 'Usar la aplicación de códigos' : 'Usar un código de recuperación' }}
        </button>
        <ng-content />
      </div>
    </form>
  `,
})
export class FormularioSegundoFactor {
  private static siguiente = 0;
  private readonly portal = inject(PortalServicio);
  protected readonly sesion = inject(SesionDelPortal);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);

  readonly titulo = input('Segundo factor');
  readonly listo = output<void>();

  protected readonly idTitulo = `portal-segundo-factor-${FormularioSegundoFactor.siguiente++}`;
  protected readonly codigo = signal('');
  protected readonly recuperacion = signal(false);
  protected readonly enviando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly errorCampo = signal<string | null>(null);

  constructor() {
    afterNextRender(() => this.enfocar());
  }

  protected cambiarModo(): void {
    this.recuperacion.update((v) => !v);
    this.codigo.set('');
    this.errorCampo.set(null);
    setTimeout(() => this.enfocar());
  }

  protected async enviar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.enviando()) return;
    this.error.set(null);
    const codigo = this.codigo().trim();
    this.errorCampo.set(codigo ? null : 'Escribe el código.');
    if (!codigo) {
      enfocarPrimerError(this.anfitrion);
      return;
    }
    this.enviando.set(true);
    const r = await this.portal.segundoFactor(
      this.recuperacion() ? { codigoRecuperacion: codigo } : { codigo },
    );
    this.enviando.set(false);
    this.codigo.set('');
    if (r.ok) this.listo.emit();
    else this.error.set(r.error.mensaje);
  }

  private enfocar(): void {
    this.anfitrion.nativeElement.querySelector<HTMLInputElement>('input')?.focus();
  }
}
