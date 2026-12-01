import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { AtajosServicio, Comando, ComandosServicio } from '@nucleo';
import { RefSuperposicion, Tecla } from '@ui';

let siguiente = 0;

/**
 * Contenido de la paleta de comandos (diseno-interfaz.md §6 y §7). Va dentro de un diálogo de
 * `SuperposicionServicio`, que pone el título, atrapa el foco y cierra con Esc. Es un combobox
 * nativo con lista: flechas mueven la opción activa, Enter la ejecuta y Ctrl K vuelve a cerrar.
 */
@Component({
  selector: 'app-paleta-comandos',
  imports: [Tecla],
  templateUrl: './paleta-comandos.html',
  styleUrl: './paleta-comandos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PaletaComandos {
  private readonly ref = inject<RefSuperposicion<string>>(RefSuperposicion);
  private readonly comandos = inject(ComandosServicio);

  private readonly numero = siguiente++;
  protected readonly idEntrada = `paleta-entrada-${this.numero}`;
  protected readonly idLista = `paleta-lista-${this.numero}`;
  protected readonly texto = signal('');
  protected readonly indice = signal(0);
  protected readonly resultados = computed<readonly Comando[]>(() => {
    // Lee la lista para que cambie al registrarse o quitarse comandos.
    this.comandos.comandos();
    return this.comandos.filtrar(this.texto());
  });
  protected readonly activo = computed(() =>
    Math.min(this.indice(), Math.max(0, this.resultados().length - 1)),
  );

  constructor() {
    const baja = inject(AtajosServicio).registrar({
      tecla: 'Ctrl+K',
      alcance: 'dialogo',
      accion: () => this.ref.cerrar(),
    });
    inject(DestroyRef).onDestroy(baja);
  }

  protected idOpcion(i: number): string {
    return `${this.idLista}-${i}`;
  }

  protected alEscribir(evento: Event): void {
    this.texto.set((evento.target as HTMLInputElement).value);
    this.indice.set(0);
  }

  protected alTeclear(evento: KeyboardEvent): void {
    const n = this.resultados().length;
    if (evento.key === 'ArrowDown' && n > 0) {
      this.indice.set((this.activo() + 1) % n);
    } else if (evento.key === 'ArrowUp' && n > 0) {
      this.indice.set((this.activo() - 1 + n) % n);
    } else if (evento.key === 'Home' && n > 0) {
      this.indice.set(0);
    } else if (evento.key === 'End' && n > 0) {
      this.indice.set(n - 1);
    } else if (evento.key === 'Enter') {
      const elegido = this.resultados()[this.activo()];
      if (elegido) this.elegir(elegido);
    } else {
      return;
    }
    evento.preventDefault();
  }

  protected elegir(comando: Comando): void {
    this.ref.cerrar(comando.id);
  }
}
