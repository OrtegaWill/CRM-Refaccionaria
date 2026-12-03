import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  afterNextRender,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { IntentoLogico } from '@nucleo';
import type { ErrorDeApi } from '@nucleo/fiscal';
import { FiscalServicio, errorDeCampo } from '@nucleo/fiscal';
import { Aviso, Boton, Campo, NotificacionServicio, RefSuperposicion } from '@ui';

/** El máximo por archivo del punto 14. */
export const MAXIMO_DE_ARCHIVO = 64 * 1024;

function revisarArchivo(archivo: File | null, nombre: string): string | null {
  if (!archivo) return `Elige el archivo ${nombre}.`;
  if (archivo.size === 0) return 'El archivo está vacío.';
  return archivo.size > MAXIMO_DE_ARCHIVO ? 'El archivo mide más de 64 KB.' : null;
}

/**
 * Carga del certificado de sello (SPEC-FIS-001 §6.1 punto 14). La contraseña viaja una vez: se borra del campo en cuanto
 * hay una respuesta definitiva y al cerrar, no entra en la clave de idempotencia, ni en la dirección, el almacenamiento
 * del navegador o el registro.
 */
@Component({
  selector: 'app-certificado-formulario',
  imports: [Aviso, Boton, Campo],
  template: `
    <form class="formulario" novalidate autocomplete="off" (submit)="guardar($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      <p class="ayuda">
        El certificado nuevo reemplaza al activo. La contraseña no se guarda y la llave no se puede
        volver a leer.
      </p>
      <label class="etiqueta" for="fis-cer">Certificado (.cer)</label>
      <input
        id="fis-cer"
        type="file"
        accept=".cer"
        data-cer
        [attr.aria-invalid]="errorCer() ? 'true' : null"
        (change)="elegirCer($event)"
      />
      @if (errorCer(); as m) {
        <p class="ayuda" role="alert" data-error-cer>{{ m }}</p>
      }
      <label class="etiqueta" for="fis-key">Llave privada (.key)</label>
      <input
        id="fis-key"
        type="file"
        accept=".key"
        data-key
        [attr.aria-invalid]="errorKey() ? 'true' : null"
        (change)="elegirKey($event)"
      />
      @if (errorKey(); as m) {
        <p class="ayuda" role="alert" data-error-key>{{ m }}</p>
      }
      <ui-campo
        #campoContrasena
        etiqueta="Contraseña de la llave"
        tipo="password"
        [valor]="contrasena()"
        (valorChange)="cambiarContrasena($event)"
        [error]="errorContrasena()"
      />
      <label class="casilla-fila">
        <input
          class="casilla"
          type="checkbox"
          data-es-de-sello
          [checked]="esDeSello()"
          (change)="declarar($event)"
        />
        Confirmo que es un certificado de sello digital y no una e.firma
      </label>
      @if (errorSello(); as m) {
        <p class="ayuda" role="alert" data-error-sello>{{ m }}</p>
      }
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(false)">
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
          Cargar certificado
        </button>
      </div>
    </form>
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FormularioDeCertificado {
  private readonly api = inject(FiscalServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly intento = new IntentoLogico();

  private cer: File | null = null;
  private key: File | null = null;
  /** Cuenta los cambios de la captura: identifica el intento sin tocar el contenido secreto. */
  private captura = 0;
  protected readonly contrasena = signal('');
  protected readonly esDeSello = signal(false);
  protected readonly errorCer = signal<string | null>(null);
  protected readonly errorKey = signal<string | null>(null);
  protected readonly errorContrasena = signal<string | null>(null);
  protected readonly errorSello = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);

  private readonly campoContrasena = viewChild.required('campoContrasena', { read: ElementRef });

  constructor() {
    inject(DestroyRef).onDestroy(() => this.olvidar());
    // `ui-campo` no expone `autocomplete`: se pone en su entrada para que el navegador no la guarde ni la rellene.
    afterNextRender(() => {
      const campo = this.campoContrasena().nativeElement as HTMLElement;
      campo.querySelector('input')?.setAttribute('autocomplete', 'new-password');
    });
  }

  protected elegirCer(evento: Event): void {
    this.cer = (evento.target as HTMLInputElement).files?.[0] ?? null;
    this.captura++;
    this.errorCer.set(this.cer ? revisarArchivo(this.cer, '.cer') : null);
  }

  protected elegirKey(evento: Event): void {
    this.key = (evento.target as HTMLInputElement).files?.[0] ?? null;
    this.captura++;
    this.errorKey.set(this.key ? revisarArchivo(this.key, '.key') : null);
  }

  protected cambiarContrasena(valor: string): void {
    this.contrasena.set(valor);
    this.captura++;
  }

  protected declarar(evento: Event): void {
    this.esDeSello.set((evento.target as HTMLInputElement).checked);
    this.captura++;
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.error.set(null);
    const { cer, key } = this;
    const contrasena = this.contrasena();
    this.errorCer.set(revisarArchivo(cer, '.cer'));
    this.errorKey.set(revisarArchivo(key, '.key'));
    this.errorContrasena.set(contrasena ? null : 'Escribe la contraseña de la llave.');
    this.errorSello.set(this.esDeSello() ? null : 'Confirma que es un certificado de sello.');
    if (this.errorCer() || this.errorKey() || this.errorContrasena() || this.errorSello()) return;

    this.ocupado.set(true);
    const r = await this.intento.ejecutar({ captura: this.captura }, (k) =>
      this.api.subirCertificado({ cer: cer!, key: key!, contrasena, esDeSello: true }, k),
    );
    this.ocupado.set(false);
    if (!r.ok) {
      // Sin respuesta definitiva la captura se conserva, para repetir el mismo envío con la misma clave.
      if (this.intento.vigente === null) this.contrasena.set('');
      this.error.set(r.error);
      this.errorCer.set(errorDeCampo(r.error, 'cer'));
      this.errorKey.set(errorDeCampo(r.error, 'key'));
      this.errorContrasena.set(errorDeCampo(r.error, 'contrasena'));
      return;
    }
    this.olvidar();
    this.notificaciones.mostrar('Certificado cargado');
    this.ref.cerrar(true);
  }

  private olvidar(): void {
    this.contrasena.set('');
    this.cer = null;
    this.key = null;
  }
}
