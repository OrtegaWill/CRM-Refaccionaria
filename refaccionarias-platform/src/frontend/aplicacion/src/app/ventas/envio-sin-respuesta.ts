import { ChangeDetectionStrategy, Component, input, output, signal } from '@angular/core';
import { Aviso, Boton } from '@ui';
import type { ClaseDeEntrada, CobroSinConfirmar, ControladorDeCobro } from './cobro';

interface TextosDeAnterior {
  readonly titulo: string;
  /** Lo que no hay que volver a hacer. */
  readonly repetir: string;
}

const DE_ANTICIPO: TextosDeAnterior = {
  titulo: 'Un anticipo anterior sin confirmar',
  repetir: 'recibir ese anticipo',
};

const DE_ANTERIOR: Readonly<Record<ClaseDeEntrada, TextosDeAnterior>> = {
  venta: { titulo: 'Un cobro anterior sin confirmar', repetir: 'cobrar esa misma venta' },
  pendiente: {
    titulo: 'Una venta pendiente de cobro anterior sin confirmar',
    repetir: 'dejar pendiente esa misma venta',
  },
  credito: {
    titulo: 'Una venta a crédito anterior sin confirmar',
    repetir: 'vender a crédito esa misma venta',
  },
  cobro: { titulo: 'Un cobro anterior sin confirmar', repetir: 'cobrar ese mismo documento' },
  abono: { titulo: 'Un abono anterior sin confirmar', repetir: 'cobrar ese abono' },
  reversa: {
    titulo: 'Una reversa de abono anterior sin confirmar',
    repetir: 'revertir ese mismo abono',
  },
  incierta: {
    titulo: 'Una operación de caja anterior sin confirmar',
    repetir: 'repetir esa operación',
  },
};

/**
 * El cobro del que no se sabe si quedó registrado (IT-033, criterio 3). Lo único que ofrece es repetir **ese mismo** envío
 * (misma clave, mismo cuerpo) o consultar al servidor si ya está: jamás cobrar de nuevo con otros datos ni con otra clave.
 */
@Component({
  selector: 'app-envio-sin-respuesta',
  imports: [Aviso, Boton],
  template: `
    @switch (controlador().fase()) {
      @case ('por-confirmar') {
        <ui-aviso
          tono="advertencia"
          [titulo]="'No sabemos si el ' + cosa() + ' quedó registrado'"
          data-por-confirmar
        >
          @if (controlador().hayEnvio) {
            No se recibió respuesta. No vuelvas a cobrar: reintenta con los mismos datos o consulta
            si ya está registrado.
          } @else {
            Al recargar no se pudo confirmar. No vuelvas a cobrar lo mismo: solo se puede consultar
            si ya está registrado, porque esta pantalla ya no tiene esos datos para repetirlo.
          }
          <span class="acciones">
            @if (controlador().hayEnvio) {
              <button
                uiBoton
                type="button"
                variante="primario"
                data-reintentar
                (click)="reintentar()"
              >
                Reintentar con los mismos datos
              </button>
            }
            <button uiBoton type="button" data-consultar (click)="consultar()">
              Consultar si ya se registró
            </button>
          </span>
        </ui-aviso>
      }
      @case ('consultando') {
        <ui-aviso tono="informacion" data-consultando>Consultando al servidor…</ui-aviso>
      }
      @case ('no-registrado') {
        <ui-aviso
          tono="advertencia"
          [titulo]="'El ' + cosa() + ' no quedó registrado'"
          data-no-registrado
        >
          @if (controlador().hayEnvio) {
            El servidor confirmó que no recibió ese {{ cosa() }}. Puedes repetirlo con los mismos
            datos o cancelarlo para volver a capturar.
          } @else {
            El servidor confirmó que no recibió ese {{ cosa() }}. Ciérralo para volver a capturar.
          }
          <span class="acciones">
            @if (controlador().hayEnvio) {
              <button uiBoton type="button" variante="primario" data-repetir (click)="reintentar()">
                Repetir el {{ cosa() }}
              </button>
            }
            <button
              uiBoton
              type="button"
              data-cancelar-envio
              (click)="controlador().cancelarEnvio()"
            >
              {{ controlador().hayEnvio ? 'Cancelar el ' + cosa() : 'Cerrar el aviso' }}
            </button>
          </span>
        </ui-aviso>
      }
    }
    @for (x of controlador().sinConfirmar(); track x.documentoId) {
      <ui-aviso tono="advertencia" [titulo]="textos(x).titulo" data-sin-confirmar>
        No se pudo saber si quedó registrado y esta pantalla ya no tiene sus datos: solo se puede
        consultar. No vuelvas a {{ textos(x).repetir }} hasta saberlo.
        @if (sigueSinSaber()) {
          <span data-sigue-sin-saber>
            Sigue sin respuesta del servidor (¿sin red?). Puedes seguir con otra operación distinta
            y consultar más tarde.
          </span>
        }
        <span class="acciones">
          <button
            uiBoton
            type="button"
            data-consultar-anterior
            (click)="consultarAnterior(x.documentoId)"
          >
            Consultar si ya se registró
          </button>
        </span>
      </ui-aviso>
    }
  `,
  styles: `
    :host {
      display: block;
    }
    .acciones {
      display: flex;
      flex-wrap: wrap;
      gap: var(--space-2);
      margin-top: var(--space-2);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class EnvioSinRespuesta {
  readonly controlador = input.required<ControladorDeCobro>();

  /** Cómo se llama lo que se envió: en la pantalla de anticipos no es un «cobro» ni una «venta» (IT-101). */
  protected cosa(): string {
    return this.controlador().modo() === 'anticipo' ? 'anticipo' : 'cobro';
  }
  /** El aviso de lo apartado dice qué era (IT-284). El anticipo lo dice su modo: su pantalla es otra. */
  protected textos(x: CobroSinConfirmar): TextosDeAnterior {
    if (x.modo === 'anticipo') return DE_ANTICIPO;
    return DE_ANTERIOR[this.controlador().claseRecuperada(x.documentoId)];
  }

  protected reintentar(): void {
    void this.controlador().reintentar();
  }
  /** Una operación apartada se resolvió: `si` quedó registrada, `no` no existe y se liberó. */
  readonly resuelta = output<{ documentoId: string; existe: 'si' | 'no' }>();
  protected readonly sigueSinSaber = signal(false);

  protected async consultarAnterior(documentoId: string): Promise<void> {
    const r = await this.controlador().consultarSinConfirmar(documentoId);
    this.sigueSinSaber.set(r === 'desconocido');
    if (r !== 'desconocido') this.resuelta.emit({ documentoId, existe: r });
  }

  protected consultar(): void {
    void this.controlador().consultar();
  }
}
