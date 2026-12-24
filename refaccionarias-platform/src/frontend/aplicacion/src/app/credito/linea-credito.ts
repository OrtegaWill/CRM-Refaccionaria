import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { SesionServicio, tienePermiso } from '@nucleo';
import { FinanzasServicio } from '@nucleo/finanzas';
import type { ErrorDeApi, LineaDeCredito } from '@nucleo/finanzas';
import type { Tercero } from '@nucleo/terceros';
import { Aviso, Boton, EstadoVacio, Insignia, SuperposicionServicio } from '@ui';
import { SelectorTercero } from '../compras/selector-tercero';
import { diasVencidos, importeFin, MENSAJE_SIN_CREDITO } from './comun-fin';
import { mostrarFecha } from '../ter-cat/comun';
import { LineaFormulario } from './linea-formulario';
import { PERMISOS_FIN } from './permisos';

/**
 * Crédito de un cliente (IT-038; SPEC-FIN-001 §5.1, BR-FIN-001 y BR-FIN-002, FR-FIN-001 y FR-FIN-002). Se elige al cliente y se
 * ve su línea: límite, plazo, **saldo, disponible y vencido tal como los calcula el servidor** (la pantalla no suma nada).
 * Sin límite asignado no hay crédito y la pantalla lo dice. Asignar o cambiar el crédito pide `fin.credito.administrar`.
 */
@Component({
  selector: 'app-linea-credito',
  imports: [Aviso, Boton, EstadoVacio, Insignia, SelectorTercero],
  template: `
    <section class="pagina" aria-labelledby="titulo-linea-credito">
      <header class="encabezado">
        <h2 id="titulo-linea-credito">Crédito de clientes</h2>
      </header>
      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para administrar el crédito">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        <app-selector-tercero
          combo
          etiqueta="Cliente"
          rol="cliente"
          marcador="Busca y elige un cliente"
          [(valor)]="clienteId"
          (elegido)="alElegir($event)"
        />
        @if (cargando()) {
          <p class="texto" role="status">Cargando crédito…</p>
        } @else if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            <button uiBoton type="button" (click)="cargar()">Reintentar</button>
          </ui-aviso>
        } @else if (clienteId() && cargado()) {
          @if (linea(); as l) {
            <p class="insignias" data-estado-credito>
              <ui-insignia
                [tono]="l.estado === 'activa' ? 'correcto' : 'neutra'"
                [texto]="l.estado === 'activa' ? 'Crédito activo' : 'Crédito cancelado'"
              />
              @if (l.vencido.bloqueado) {
                <ui-insignia tono="peligro" texto="Bloqueado por documentos vencidos" />
              }
              @if (l.excedido) {
                <ui-insignia tono="advertencia" texto="Saldo mayor que el límite" />
              }
            </p>
            <dl class="datos" data-linea>
              <dt>Cliente</dt>
              <dd>{{ l.tercero.nombre }}</dd>
              <dt>Límite</dt>
              <dd data-limite>{{ importe(l.limite) }}</dd>
              <dt>Plazo</dt>
              <dd data-plazo>{{ l.diasPlazo }} días</dd>
              <dt>Saldo</dt>
              <dd data-saldo>{{ importe(l.saldo) }}</dd>
              <dt>Disponible</dt>
              <dd data-disponible>{{ importe(l.disponible) }}</dd>
              @if (l.vencido.bloqueado) {
                <dt>Vencido</dt>
                <dd data-vencido>
                  {{ importe(l.vencido.importe) }}
                  @if (l.vencido.documentos) {
                    en {{ l.vencido.documentos }} documentos
                  }
                  @if (dias(l.vencido.diasMaximo)) {
                    (el más antiguo, {{ dias(l.vencido.diasMaximo) }})
                  }
                </dd>
              }
              <dt>Actualizado</dt>
              <dd>{{ fecha(l.actualizadoEn) }}</dd>
            </dl>
            @if (l.estado === 'cancelada') {
              <ui-aviso tono="informacion" data-cancelada>
                El cliente no puede comprar a crédito, pero sí puede abonar a lo que debe.
              </ui-aviso>
            }
            <div class="acciones">
              <button
                uiBoton
                type="button"
                variante="primario"
                data-cambiar
                (click)="abrirFormulario()"
              >
                {{
                  l.estado === 'cancelada' ? 'Reactivar o cambiar el crédito' : 'Cambiar el crédito'
                }}
              </button>
            </div>
          } @else {
            <ui-aviso tono="informacion" data-sin-credito>{{ sinCredito }}</ui-aviso>
            <div class="acciones">
              <button
                uiBoton
                type="button"
                variante="primario"
                data-asignar
                (click)="abrirFormulario()"
              >
                Asignar crédito
              </button>
            </div>
          }
        }
      }
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LineaCredito {
  private readonly api = inject(FinanzasServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);

  protected readonly puede = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_FIN.credito),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puede());
  protected readonly clienteId = signal<string | null>(null);
  private nombre = '';
  protected readonly linea = signal<LineaDeCredito | null>(null);
  protected readonly cargado = signal(false);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly sinCredito = MENSAJE_SIN_CREDITO;
  protected importe = importeFin;
  protected dias = diasVencidos;
  protected fecha = mostrarFecha;
  private numero = 0;

  protected alElegir(t: Tercero | null): void {
    this.nombre = t?.nombre ?? '';
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    const id = this.clienteId();
    const mia = ++this.numero;
    this.linea.set(null);
    this.cargado.set(false);
    this.error.set(null);
    if (!id || !this.puede()) return;
    this.cargando.set(true);
    const r = await this.api.obtenerCredito(id);
    if (mia !== this.numero) return;
    this.cargando.set(false);
    if (r.ok) {
      this.linea.set(r.valor);
      this.cargado.set(true);
    } else this.error.set(r.error);
  }

  protected async abrirFormulario(): Promise<void> {
    const id = this.clienteId();
    if (!id || !this.puede()) return;
    const ref = this.superposicion.abrirPanel<boolean, unknown>(LineaFormulario, {
      titulo: this.linea() ? 'Cambiar el crédito' : 'Asignar crédito',
      datos: {
        terceroId: id,
        nombre: this.linea()?.tercero.nombre ?? this.nombre,
        linea: this.linea(),
        alResponderTarde: () => void this.releer(),
      },
      ancho: 'amplio',
    });
    // Se cierre como se cierre se vuelve a leer: el cambio pudo quedar aplicado.
    if ((await firstValueFrom(ref.cerrado)) === true) await this.cargar();
    else await this.releer();
  }

  /** Vuelve a leer sin vaciar la ficha mientras tanto: el foco se queda en el botón que abrió el panel. */
  private async releer(): Promise<void> {
    const id = this.clienteId();
    if (!id || !this.puede()) return;
    const mia = ++this.numero;
    const r = await this.api.obtenerCredito(id);
    if (mia !== this.numero) return;
    this.cargando.set(false);
    if (r.ok) {
      this.linea.set(r.valor);
      this.cargado.set(true);
      this.error.set(null);
    } else this.error.set(r.error);
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
