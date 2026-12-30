import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import type { ErrorDeApi, ResultadoApi } from '@nucleo/comun/llamar-api';
import {
  Aviso,
  Boton,
  DATOS_SUPERPOSICION,
  Insignia,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { operacionEnDialogo } from '@ui/superposicion/operacion-en-dialogo';
import { CampoFecha } from '../administracion/compartido/campo-fecha';
import { confirmar } from '../administracion/compartido/confirmacion';
import { conMensajeDeConflicto } from '../inventarios/comun-inv';
import { aFechaIso, mostrarFecha } from '../ter-cat/comun';
import {
  DocumentoPorPagar,
  ETIQUETA_DE_APLICACION,
  ETIQUETA_DE_POR_PAGAR,
  PorPagarServicio,
  diasVencidos,
  importeFin,
} from './comun-fin';
import { PERMISOS_FIN } from './permisos';

export interface DatosDelDetalleDePorPagar {
  readonly id: string;
}

type Escritura = ResultadoApi<DocumentoPorPagar>;

/**
 * Detalle de un documento por pagar con sus aplicaciones y, con `fin.cxp.administrar`, su programación de pago
 * (SPEC-FIN-002 §5.2, US-FIN-011). Programar solo pone o quita una fecha: no toca el saldo (BR-FIN-004). Un 409 de versión
 * no se reenvía: se vuelve a leer el documento y la persona confirma otra vez. Con la respuesta perdida se repite el mismo
 * envío, con la misma clave. Tampoco hay aquí pago ni reversa: llegan con F2.
 */
@Component({
  selector: 'app-por-pagar-detalle',
  imports: [Aviso, Boton, CampoFecha, Insignia],
  template: `
    @if (errorLectura(); as e) {
      <ui-aviso tono="peligro" data-error-lectura>
        {{ e.mensaje }}
        <button uiBoton type="button" data-releer (click)="leer()">Reintentar</button>
      </ui-aviso>
    } @else if (doc(); as d) {
      <form class="formulario" novalidate (submit)="programar($event)">
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
        }
        @if (porConfirmar()) {
          <ui-aviso tono="advertencia" data-por-confirmar>
            No sabemos si se guardó. Reintente: se vuelve a enviar exactamente lo mismo.
            <button
              uiBoton
              type="button"
              data-reintentar
              [disabled]="operacion.enVuelo()"
              (click)="reintentar()"
            >
              Reintentar
            </button>
          </ui-aviso>
        }
        <dl class="datos" data-documento>
          <dt>Proveedor</dt>
          <dd>{{ d.proveedor.nombre }}</dd>
          <dt>Folio del proveedor</dt>
          <dd>{{ d.folioProveedor }}</dd>
          <dt>Fecha del documento</dt>
          <dd>{{ dia(d.fechaDocumento) }}</dd>
          <dt>Vence</dt>
          <dd>{{ dia(d.vence) }}</dd>
          <dt>Programado para</dt>
          <dd data-programada>
            {{ d.fechaProgramada ? dia(d.fechaProgramada) : 'Sin programar' }}
          </dd>
          <dt>Importe</dt>
          <dd>{{ importe(d.importe) }}</dd>
          <dt>Saldo</dt>
          <dd data-saldo>{{ importe(d.saldo) }}</dd>
          <dt>Estado</dt>
          <dd>
            <ui-insignia
              [tono]="d.estado === 'abierto' ? (d.vencido ? 'peligro' : 'informacion') : 'neutra'"
              [texto]="d.estado === 'abierto' && d.vencido ? 'Vencido' : etiquetaEstado(d.estado)"
            />
            @if (d.estado === 'abierto' && d.diasVencido > 0) {
              <span> hace {{ dias(d.diasVencido) }}</span>
            }
          </dd>
        </dl>

        <h3>Aplicaciones</h3>
        @if (d.aplicaciones?.length) {
          <table class="tabla-simple" aria-label="Aplicaciones del documento" data-aplicaciones>
            <thead>
              <tr>
                <th scope="col">Fecha</th>
                <th scope="col">Movimiento</th>
                <th scope="col" class="cifra">Importe</th>
              </tr>
            </thead>
            <tbody>
              @for (a of d.aplicaciones; track a.id) {
                <tr data-aplicacion>
                  <td>{{ fecha(a.creadoEn) }}</td>
                  <td>{{ etiquetaAplicacion(a.tipo) }}</td>
                  <td class="cifra">{{ importe(a.importe) }}</td>
                </tr>
              }
            </tbody>
          </table>
        } @else {
          <p class="texto" data-sin-aplicaciones>Este documento no tiene aplicaciones.</p>
        }

        @if (puedeProgramar() && d.estado === 'abierto') {
          <app-campo-fecha
            etiqueta="Fecha de pago programada (AAAA-MM-DD; vacía la quita)"
            [(valor)]="fechaProgramada"
            [error]="errorFecha()"
            [deshabilitado]="bloqueado()"
          />
        }
        <div class="acciones">
          <button
            uiBoton
            type="button"
            variante="fantasma"
            data-cerrar
            (click)="ref.intentarCerrar(false)"
          >
            {{ puedeProgramar() && d.estado === 'abierto' ? 'Cancelar' : 'Cerrar' }}
          </button>
          @if (puedeProgramar() && d.estado === 'abierto') {
            <button uiBoton type="submit" variante="primario" data-guardar [disabled]="bloqueado()">
              Guardar programación
            </button>
          }
        </div>
      </form>
    } @else {
      <p class="texto" role="status">Cargando el documento…</p>
    }
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PorPagarDetalle {
  private readonly api = inject(PorPagarServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDelDetalleDePorPagar;
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);

  protected readonly doc = signal<DocumentoPorPagar | null>(null);
  protected readonly errorLectura = signal<ErrorDeApi | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly errorFecha = signal<string | null>(null);
  protected readonly fechaProgramada = signal('');
  private fechaLeida = '';
  private readonly usuario = this.sesion.usuario();
  private lectura = 0;

  protected readonly envio = new EnvioCongelado<null, Escritura>();
  protected readonly porConfirmar = this.envio.porConfirmar;
  protected readonly operacion = operacionEnDialogo(this.ref, {
    confirmarCierre: () =>
      confirmar(this.superposicion, {
        titulo: 'Programación sin confirmar',
        mensaje:
          'La programación pudo quedar guardada. Si cierra, revise la lista antes de repetirla. ¿Cerrar de todos modos?',
        textoConfirmar: 'Cerrar sin confirmar',
        destructiva: true,
      }),
    sinRespuesta: () => this.envio.porConfirmar(),
    alDescartar: () =>
      this.fechaProgramada().trim() === this.fechaLeida
        ? true
        : confirmar(this.superposicion, {
            titulo: 'Descartar la fecha escrita',
            mensaje: 'Usted escribió una fecha que no se ha guardado. ¿Descartarla?',
            textoConfirmar: 'Descartar',
            destructiva: true,
          }),
  });
  protected readonly bloqueado = computed(() => this.operacion.enVuelo() || this.porConfirmar());
  protected readonly puedeProgramar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_FIN.cxpAdministrar),
  );

  protected readonly importe = (n: number) => importeFin(n);
  protected readonly dia = (f: string) => f.slice(0, 10);
  protected readonly fecha = (f: string) => mostrarFecha(f);
  protected readonly dias = diasVencidos;
  protected readonly etiquetaEstado = (e: DocumentoPorPagar['estado']) => ETIQUETA_DE_POR_PAGAR[e];
  protected readonly etiquetaAplicacion = (t: string) => ETIQUETA_DE_APLICACION[t] ?? t;

  constructor() {
    void this.leer();
  }

  protected async leer(conservarFecha = false): Promise<void> {
    const mia = ++this.lectura;
    this.errorLectura.set(null);
    const r = await this.api.obtener(this.datos.id);
    if (mia !== this.lectura || this.ref.cerrada) return;
    if (!r.ok) {
      this.errorLectura.set(r.error);
      return;
    }
    this.doc.set(r.valor);
    this.fechaLeida = r.valor.fechaProgramada?.slice(0, 10) ?? '';
    if (!conservarFecha) this.fechaProgramada.set(this.fechaLeida);
  }

  protected async programar(evento: Event): Promise<void> {
    evento.preventDefault();
    const d = this.doc();
    if (!d || this.bloqueado() || !this.puedeProgramar()) return;
    this.error.set(null);
    const texto = this.fechaProgramada().trim();
    if (texto !== '' && aFechaIso(texto) === null) {
      this.errorFecha.set(
        'Escriba una fecha real con el formato AAAA-MM-DD, por ejemplo 2026-12-31.',
      );
      return;
    }
    this.errorFecha.set(null);
    const cuerpo = { fechaProgramada: texto === '' ? null : texto, version: d.version };
    await this.resolver(
      await this.operacion.enviar(() =>
        this.envio.enviar(null, (k) => this.api.programar(d.id, cuerpo, k)),
      ),
    );
  }

  protected async reintentar(): Promise<void> {
    if (this.operacion.enVuelo() || !this.porConfirmar()) return;
    await this.resolver(await this.operacion.enviar(() => this.envio.reintentar()));
  }

  private async resolver(
    e: { destino: 'aplicado' | 'no-aplicado' | 'por-confirmar'; resultado: Escritura } | null,
  ): Promise<void> {
    if (!e) return;
    if (this.operacion.soltada()) {
      this.avisarTarde(e.destino);
      return;
    }
    // Terminó la sesión: nada se hace ni se avisa (IT-029).
    if (this.ref.cerrada) return;
    if (e.destino === 'por-confirmar') return;
    const r = e.resultado;
    if (r.ok) {
      this.notificaciones.mostrar('Programación guardada');
      this.ref.cerrar(true);
      return;
    }
    this.error.set(
      conMensajeDeConflicto(
        r.error,
        'Otra persona cambió este documento mientras usted trabajaba. Se volvió a leer; revise la fecha y confirme de nuevo.',
      ),
    );
    // Otra persona cambió el documento: nada se reenvía; se vuelve a leer y se confirma de nuevo.
    if (r.error.codigo === 'core.version_obsoleta') await this.leer(true);
  }

  private avisarTarde(destino: 'aplicado' | 'no-aplicado' | 'por-confirmar'): void {
    const estado = this.sesion.estado();
    if (estado === 'sin-sesion' || estado === 'terminal-no-autorizada') return;
    if (this.sesion.usuario() !== this.usuario) return;
    this.notificaciones.mostrar(
      destino === 'aplicado'
        ? 'La programación que usted cerró sí quedó guardada.'
        : destino === 'no-aplicado'
          ? 'La programación que usted cerró no se guardó.'
          : 'No sabemos si la programación que usted cerró quedó guardada: revise la lista.',
    );
  }
}
