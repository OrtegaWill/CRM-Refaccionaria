import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { IntentoLogico, SesionServicio, tienePermiso } from '@nucleo';
import { InventariosServicio } from '@nucleo/inventarios';
import type { Ajuste, ErrorDeApi } from '@nucleo/inventarios';
import {
  Aviso,
  Boton,
  DATOS_SUPERPOSICION,
  Insignia,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { mostrarFecha } from '../ter-cat/comun';
import { pedirMotivo } from '../ter-cat/motivo';
import { AlmacenesDeInv } from './almacenes.servicio';
import { cantidad, conMensajeDeConflicto, costoUnitario, persona } from './comun-inv';
import { MotivosDeInv } from './motivos.servicio';
import { PERMISOS_INV } from './permisos';

export const ETIQUETA_DE_AJUSTE = {
  solicitado: 'Solicitado',
  autorizado: 'Autorizado',
  rechazado: 'Rechazado',
} as const;
export const TONO_DE_AJUSTE = {
  solicitado: 'advertencia',
  autorizado: 'correcto',
  rechazado: 'neutra',
} as const;

/**
 * Detalle de un ajuste o merma (IT-030; SPEC-INV-002 §5.1, FR-INV-010; BR-INV-005 y BR-CORE-004). Autorizar genera un
 * movimiento nuevo por línea, en la misma transacción; rechazar no genera ninguno y pide motivo. Pasado su límite por
 * rol, el servidor responde 428 y la autorización se pide en la misma terminal (la atiende el interceptor). Quien lo
 * solicitó no puede autorizarlo si el parámetro no lo permite. El costo de las líneas aparece solo con `cat.costo.consultar`.
 */
@Component({
  selector: 'app-ajuste-detalle',
  imports: [Aviso, Boton, Insignia],
  template: `
    <div class="formulario">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      @if (ajuste(); as a) {
        <p class="insignias">
          <ui-insignia [tono]="tono(a.estado)" [texto]="etiqueta(a.estado)" />
          @if (a.autoautorizada) {
            <ui-insignia tono="advertencia" texto="Autoautorizado" />
          }
        </p>
        <dl class="datos" data-datos>
          <dt>Folio</dt>
          <dd>{{ a.folio }}</dd>
          <dt>Clase</dt>
          <dd>{{ a.clase === 'merma' ? 'Merma' : 'Ajuste' }}</dd>
          <dt>Almacén</dt>
          <dd>{{ almacenes.nombre(a.almacenId) }}</dd>
          <dt>Motivo</dt>
          <dd>{{ motivo(a.motivoId) }}</dd>
          @if (a.observaciones) {
            <dt>Observaciones</dt>
            <dd>{{ a.observaciones }}</dd>
          }
          <dt>Solicitado</dt>
          <dd>{{ persona(a.solicitadoPor) }} · {{ fecha(a.solicitadoEn) }}</dd>
          @if (a.autorizadoEn) {
            <dt>Autorizado</dt>
            <dd>{{ persona(a.autorizadoPor) }} · {{ fecha(a.autorizadoEn) }}</dd>
          }
          @if (a.conteoId) {
            <dt>Origen</dt>
            <dd data-origen>Nació de un conteo</dd>
          }
          @if (a.traspasoId) {
            <dt>Origen</dt>
            <dd data-origen>Nació de la diferencia de un traspaso</dd>
          }
        </dl>
        <table class="tabla-simple" aria-label="Líneas del ajuste" data-lineas>
          <thead>
            <tr>
              <th scope="col">Producto</th>
              <th scope="col">Sentido</th>
              <th scope="col" class="cifra">Cantidad</th>
              @if (puedeCosto()) {
                <th scope="col" class="cifra">Costo unitario</th>
              }
              <th scope="col">Movimiento</th>
            </tr>
          </thead>
          <tbody>
            @for (l of a.lineas; track l.id) {
              <tr data-linea>
                <td>{{ l.codigo }}{{ l.nombre ? ' · ' + l.nombre : '' }}</td>
                <td>{{ l.sentido === 1 ? 'Entrada' : 'Salida' }}</td>
                <td class="cifra">{{ cant(l.cantidad) }}</td>
                @if (puedeCosto()) {
                  <td class="cifra">{{ costo(l.costoUnitario) }}</td>
                }
                <td>{{ l.movimientoId ? 'Registrado' : '' }}</td>
              </tr>
            }
          </tbody>
        </table>
        <div class="acciones">
          <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(false)">
            Cerrar
          </button>
          @if (puedeAutorizar() && a.estado === 'solicitado') {
            <button
              uiBoton
              type="button"
              variante="destructivo"
              data-rechazar
              [disabled]="ocupado()"
              (click)="rechazar()"
            >
              Rechazar
            </button>
            <button
              uiBoton
              type="button"
              variante="primario"
              data-autorizar
              [disabled]="ocupado()"
              (click)="autorizar()"
            >
              Autorizar
            </button>
          }
        </div>
      } @else if (!error()) {
        <p class="texto" role="status">Cargando ajuste…</p>
      }
    </div>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AjusteDetalle {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly motivos = inject(MotivosDeInv);
  protected readonly almacenes = inject(AlmacenesDeInv);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly datos = inject(DATOS_SUPERPOSICION) as { id: string };
  private readonly intentoAutorizar = new IntentoLogico();
  private readonly intentoRechazar = new IntentoLogico();

  protected readonly ajuste = signal<Ajuste | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly puedeAutorizar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.autorizarAjuste),
  );
  protected readonly puedeCosto = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.costo),
  );
  protected etiqueta = (e: Ajuste['estado']) => ETIQUETA_DE_AJUSTE[e];
  protected tono = (e: Ajuste['estado']) => TONO_DE_AJUSTE[e];
  protected persona = persona;
  protected fecha = mostrarFecha;
  protected cant = cantidad;
  protected costo = costoUnitario;

  constructor() {
    void this.almacenes.asegurar();
    void this.motivos.asegurar();
    void this.cargar();
  }

  protected motivo(id: string): string {
    return this.motivos.lista().find((m) => m.id === id)?.descripcion ?? id;
  }

  private async cargar(): Promise<void> {
    const r = await this.api.obtenerAjuste(this.datos.id);
    if (r.ok) this.ajuste.set(r.valor);
    else this.error.set(r.error);
  }

  protected async autorizar(): Promise<void> {
    const a = this.ajuste();
    if (!a || this.ocupado()) return;
    const motivo = await pedirMotivo(this.superposicion, {
      titulo: 'Autorizar ajuste',
      mensaje:
        'Se genera un movimiento nuevo por cada línea; ninguna existencia se edita. Si pasa de tu límite se te pedirá una autorización.',
      textoConfirmar: 'Autorizar ajuste',
      obligatorio: false,
    });
    if (motivo === null) return;
    await this.resolver(
      () =>
        this.intentoAutorizar.ejecutar({ m: motivo, v: a.version }, (k) =>
          this.api.autorizarAjuste(a.id, a.version, k, motivo || undefined),
        ),
      'Ajuste autorizado',
    );
  }

  protected async rechazar(): Promise<void> {
    const a = this.ajuste();
    if (!a || this.ocupado()) return;
    const motivo = await pedirMotivo(this.superposicion, {
      titulo: 'Rechazar ajuste',
      mensaje: 'Un ajuste rechazado no genera movimientos.',
      textoConfirmar: 'Rechazar ajuste',
      obligatorio: true,
      destructiva: true,
    });
    if (!motivo) return;
    await this.resolver(
      () =>
        this.intentoRechazar.ejecutar({ m: motivo, v: a.version }, (k) =>
          this.api.rechazarAjuste(a.id, motivo, a.version, k),
        ),
      'Ajuste rechazado',
    );
  }

  private async resolver(
    llamada: () => ReturnType<InventariosServicio['autorizarAjuste']>,
    exito: string,
  ): Promise<void> {
    this.error.set(null);
    this.ocupado.set(true);
    const r = await llamada();
    if (!r.ok) {
      // Otra persona ya resolvió o cambió el ajuste: se vuelve a leer para ver su estado; no se reenvía nada.
      if (r.error.codigo === 'core.version_obsoleta') await this.cargar();
      this.ocupado.set(false);
      this.error.set(
        conMensajeDeConflicto(
          r.error,
          'Otra persona ya cambió este ajuste. Ya se volvió a leer: revisa su estado antes de decidir.',
        ),
      );
      return;
    }
    this.ocupado.set(false);
    this.notificaciones.mostrar(exito);
    this.ref.cerrar(true);
  }
}
