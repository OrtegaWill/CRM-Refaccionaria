import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { DispositivoServicio } from '@nucleo/dispositivo/dispositivo.servicio';
import { Aviso } from '@ui/aviso/aviso';
import { Boton } from '@ui/boton/boton';
import { Campo } from '@ui/campo/campo';

export const MENSAJE_CODIGO_FALTA = 'Escribe el código de 8 dígitos que te dio el administrador.';

/**
 * Pantalla «Activar esta computadora» (IT-017; SPEC-SYN-001 §6, ADR-016). Aparece en lugar del inicio de
 * sesión mientras la PC no tiene identidad. Pide el código de 8 dígitos y, si se quiere, un nombre
 * descriptivo; el par de claves lo genera el navegador al enviar. Sin contexto seguro (ni HTTPS ni
 * `localhost`) explica qué hacer y NO intenta activar. El rechazo del servidor (422) es un solo mensaje
 * para cualquier causa del código.
 */
@Component({
  selector: 'app-activar-pc',
  imports: [Aviso, Boton, Campo],
  templateUrl: './activar-pc.html',
  styleUrl: './activar-pc.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ActivarPc {
  private readonly dispositivo = inject(DispositivoServicio);

  protected readonly contextoSeguro = this.dispositivo.contextoSeguro();
  protected readonly codigo = signal('');
  protected readonly nombre = signal('');
  protected readonly enviando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly errorCodigo = signal<string | null>(null);

  protected async enviar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.enviando() || !this.contextoSeguro) return;
    this.error.set(null);
    const codigo = this.codigo().replace(/\s+/g, '');
    this.errorCodigo.set(/^\d{8}$/.test(codigo) ? null : MENSAJE_CODIGO_FALTA);
    if (this.errorCodigo()) return;

    this.enviando.set(true);
    const r = await this.dispositivo.activar(codigo, this.nombre());
    this.enviando.set(false);
    // Con éxito la aplicación pasa al inicio de sesión; el código no se conserva en ningún caso.
    this.codigo.set('');
    if (!r.correcto) this.error.set(r.mensaje);
  }
}
