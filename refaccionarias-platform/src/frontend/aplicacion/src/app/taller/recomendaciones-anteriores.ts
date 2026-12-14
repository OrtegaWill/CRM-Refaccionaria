import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  OnInit,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { Aviso, Boton, SuperposicionServicio } from '@ui';
import type { OrdenDetalle } from '@nucleo/taller';
import { confirmar } from '../administracion/compartido/confirmacion';
import { MENSAJE_POR_CONFIRMAR } from './envio-tal';
import { EscrituraConIntento } from './escritura-intento';
import { fechaHora } from './etiquetas';
import { PresupuestoServicio } from './presupuesto.servicio';
import { TableroServicio } from './tablero.servicio';
import type { Expediente } from './tablero.tipos';

type Recomendacion = Expediente['recomendaciones'][number];

/**
 * Recomendaciones pendientes de otras órdenes de la misma unidad, para atenderlas en esta (IT-602; SPEC-TAL-002 §6.1,
 * «Atender»; `POST /tal/hallazgos/{id}/atender` `{ ordenId }`). La lista sale del expediente (`tal.orden.consultar_todas`);
 * atender pide `tal.presupuesto.elaborar`. No hay ruta para deshacerlo: se confirma antes.
 */
@Component({
  selector: 'app-taller-recomendaciones-anteriores',
  imports: [Aviso, Boton],
  template: `
    @if (pendientes().length || error() || hecho() || escritura.porConfirmar()) {
      <section
        class="tarjeta"
        aria-labelledby="titulo-recomendaciones"
        data-recomendaciones-anteriores
      >
        <h3 id="titulo-recomendaciones">Recomendaciones de órdenes anteriores</h3>
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e }}
            <button uiBoton type="button" data-reintentar (click)="cargar()">Volver a leer</button>
          </ui-aviso>
        }
        @if (escritura.porConfirmar()) {
          <ui-aviso tono="advertencia" data-por-confirmar>
            {{ mensajePorConfirmar }}
            <button
              uiBoton
              type="button"
              data-repetir-envio
              [disabled]="escritura.sinServidor() || escritura.enviando()"
              (click)="escritura.reintentar()"
            >
              Repetir envío
            </button>
          </ui-aviso>
        }
        @if (hecho(); as h) {
          <div tabindex="-1" data-atendida>
            <ui-aviso tono="correcto">{{ h }}</ui-aviso>
          </div>
        }
        <ul class="lista" aria-label="Recomendaciones pendientes de la unidad">
          @for (r of pendientes(); track r.hallazgoId) {
            <li [attr.data-recomendacion]="r.hallazgoId">
              {{ r.descripcion }} · orden {{ r.folio }} · {{ fecha(r.fecha) }}
              <button
                uiBoton
                type="button"
                data-atender
                [disabled]="escritura.bloqueado()"
                (click)="atender(r)"
              >
                Atender en esta orden
              </button>
            </li>
          }
        </ul>
      </section>
    }
  `,
  styleUrls: ['./estilos.css', './ficha.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RecomendacionesAnteriores implements OnInit {
  readonly orden = input.required<OrdenDetalle>();
  readonly cambiada = output<number | null>();

  private readonly tablero = inject(TableroServicio);
  private readonly api = inject(PresupuestoServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  readonly escritura = new EscrituraConIntento();

  protected readonly mensajePorConfirmar = MENSAJE_POR_CONFIRMAR;
  protected readonly fecha = fechaHora;
  protected readonly error = signal<string | null>(null);
  protected readonly hecho = signal<string | null>(null);
  private readonly recomendaciones = signal<readonly Recomendacion[]>([]);

  /** Las de esta orden no se atienden aquí: el servidor exige otra orden de la misma unidad. */
  protected readonly pendientes = computed(() =>
    this.recomendaciones().filter((r) => r.ordenId !== this.orden().id),
  );

  ngOnInit(): void {
    void this.cargar();
  }

  async cargar(): Promise<void> {
    this.error.set(null);
    const r = await this.tablero.expediente(this.orden().unidad.id, 1);
    if (!r.ok) return this.error.set(r.error.mensaje);
    this.recomendaciones.set(r.valor.recomendaciones);
  }

  protected async atender(r: Recomendacion): Promise<void> {
    if (this.escritura.bloqueado()) return;
    const o = this.orden();
    const si = await confirmar(this.superposicion, {
      titulo: '¿Atender la recomendación en esta orden?',
      mensaje: `«${r.descripcion}», de la orden ${r.folio}, quedará atendida en la orden ${o.folio} y saldrá del expediente.`,
      textoConfirmar: 'Atender',
    });
    if (!si) return;
    this.error.set(null);
    this.hecho.set(null);
    const ordenId = o.id;
    await this.escritura.enviar(
      { hallazgoId: r.hallazgoId, ordenId },
      (k) => this.api.atenderHallazgo(r.hallazgoId, ordenId, k),
      async (res) => {
        if (res.ok) {
          this.hecho.set(`La recomendación «${r.descripcion}» quedó atendida en esta orden.`);
          this.cambiada.emit(null);
        } else this.error.set(res.error.mensaje);
        await this.cargar();
        if (res.ok)
          setTimeout(() =>
            this.host.nativeElement.querySelector<HTMLElement>('[data-atendida]')?.focus(),
          );
      },
    );
  }
}
