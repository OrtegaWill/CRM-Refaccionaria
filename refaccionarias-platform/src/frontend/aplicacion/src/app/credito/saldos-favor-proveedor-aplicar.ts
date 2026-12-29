import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { esMayor } from '@nucleo/comun/decimal';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { MENSAJE_COMA, leerImporte } from '@nucleo/comun/importe';
import type { ErrorDeApi, ResultadoApi } from '@nucleo/comun/llamar-api';
import { FinanzasServicio } from '@nucleo/finanzas';
import type {
  AplicacionDeSaldoFavorProveedor,
  PeticionDeAplicarSaldoFavorProveedor,
  SaldoFavorProveedor,
} from '@nucleo/finanzas';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { Selector } from '@ui/pesados';
import { operacionEnDialogo } from '@ui/superposicion/operacion-en-dialogo';
import { confirmar } from '../administracion/compartido/confirmacion';
import { DocumentoPorPagar, PorPagarServicio, importeFin } from './comun-fin';
import { PERMISOS_FIN } from './permisos';

export interface DatosDeAplicarSaldoFavorProveedor {
  readonly saldo: SaldoFavorProveedor;
}
type Escritura = ResultadoApi<AplicacionDeSaldoFavorProveedor>;

/** Solo los documentos abiertos, con saldo, del mismo proveedor que el saldo a favor (lo demás no se ofrece). */
export function documentosAplicables(
  docs: readonly DocumentoPorPagar[],
  proveedorId: string,
): DocumentoPorPagar[] {
  return docs.filter(
    (d) => d.proveedorId === proveedorId && d.estado === 'abierto' && esMayor(d.saldo, 0),
  );
}

/**
 * Aplicar un saldo a favor de proveedor a un documento por pagar suyo (IT-631; SPEC-FIN-002 §5.2, FR-FIN-008, DN-14). El
 * importe se captura; el tope lo decide el servidor (`fin.saldo_favor_proveedor.insuficiente`, `fin.por_pagar.excede_saldo`):
 * con esos 422 se vuelve a leer lo que cambió y lo capturado se conserva. El `operacionId` se fija al abrir: un reintento o un
 * 409 `ya_registrado` son la misma aplicación. No mueve caja ni banco.
 */
@Component({
  selector: 'app-saldo-favor-proveedor-aplicar',
  imports: [Aviso, Boton, Campo, Selector],
  template: `
    <form class="formulario" novalidate (submit)="aplicar($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          @if (saldoDelError() !== null) {
            Saldo actual: {{ importe(saldoDelError() ?? 0) }}.
          }
        </ui-aviso>
      }
      @if (porConfirmar()) {
        <ui-aviso tono="advertencia" data-por-confirmar>
          No sabemos si la aplicación quedó registrada. Reintente: se vuelve a enviar exactamente lo
          mismo.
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
      <p class="texto" data-saldo-favor>
        Saldo a favor de {{ saldo().proveedor.nombre }}: {{ importe(saldo().saldo) }}.
      </p>
      @if (errorDocumentos(); as e) {
        <ui-aviso tono="peligro" data-error-documentos>
          {{ e.mensaje }}
          <button uiBoton type="button" (click)="leerDocumentos()">Reintentar</button>
        </ui-aviso>
      } @else if (!documentosListos()) {
        <p class="texto" role="status">Cargando los documentos…</p>
      } @else if (documentos().length === 0) {
        <p class="texto" data-sin-documentos>
          Este proveedor no tiene documentos abiertos en esta sucursal.
        </p>
      }
      <ui-selector
        etiqueta="Documento por pagar"
        marcador="Elija un documento abierto"
        [opciones]="opciones()"
        [error]="errorDocumento()"
        [deshabilitado]="bloqueado()"
        [(valor)]="documentoId"
      />
      <ui-campo
        etiqueta="Importe a aplicar (pesos, con punto decimal)"
        [(valor)]="importeTexto"
        [error]="errorImporte()"
        [deshabilitado]="bloqueado()"
      />
      <div class="acciones">
        <button
          uiBoton
          type="button"
          variante="fantasma"
          data-cancelar
          (click)="ref.intentarCerrar(false)"
        >
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario" data-guardar [disabled]="bloqueado()">
          Aplicar
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SaldoFavorProveedorAplicar {
  private readonly api = inject(FinanzasServicio);
  private readonly porPagar = inject(PorPagarServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeAplicarSaldoFavorProveedor;
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly usuario = this.sesion.usuario();
  /** Fijo al abrir: el reintento es la misma aplicación. */
  private readonly operacionId = uuidV7();

  /** El saldo a favor que se muestra; se vuelve a leer con un 422 `insuficiente`. */
  protected readonly saldo = signal<SaldoFavorProveedor>(this.datos.saldo);
  protected readonly documentoId = signal<string | null>(null);
  protected readonly importeTexto = signal('');
  protected readonly documentos = signal<readonly DocumentoPorPagar[]>([]);
  protected readonly documentosListos = signal(false);
  protected readonly errorDocumentos = signal<ErrorDeApi | null>(null);
  protected readonly errorDocumento = signal<string | null>(null);
  protected readonly errorImporte = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly saldoDelError = signal<number | null>(null);

  protected readonly opciones = computed(() =>
    this.documentos().map((d) => ({
      valor: d.id,
      etiqueta: `${d.folioProveedor} · vence ${d.vence.slice(0, 10)} · saldo ${importeFin(d.saldo)}`,
    })),
  );

  protected readonly envio = new EnvioCongelado<null, Escritura>();
  protected readonly porConfirmar = this.envio.porConfirmar;
  protected readonly operacion = operacionEnDialogo(this.ref, {
    confirmarCierre: () =>
      confirmar(this.superposicion, {
        titulo: 'Aplicación sin confirmar',
        mensaje:
          'La aplicación pudo quedar registrada. Si cierra, revise las aplicaciones del saldo a favor antes de repetirla. ¿Cerrar de todos modos?',
        textoConfirmar: 'Cerrar sin confirmar',
        destructiva: true,
      }),
    sinRespuesta: () => this.envio.porConfirmar(),
    alDescartar: () =>
      !this.documentoId() && this.importeTexto().trim() === ''
        ? true
        : confirmar(this.superposicion, {
            titulo: 'Descartar la aplicación',
            mensaje: 'Usted capturó datos que no se han guardado. ¿Descartarlos?',
            textoConfirmar: 'Descartar',
            destructiva: true,
          }),
  });
  protected readonly bloqueado = computed(() => this.operacion.enVuelo() || this.porConfirmar());
  protected readonly importe = (n: number) => importeFin(n);
  private lectura = 0;

  constructor() {
    void this.leerDocumentos();
  }

  protected async leerDocumentos(): Promise<void> {
    const mia = ++this.lectura;
    this.errorDocumentos.set(null);
    const proveedor = this.saldo().proveedorId;
    const r = await this.porPagar.listar({
      pagina: 1,
      tamano: 200,
      proveedorId: proveedor,
      estado: 'abierto',
    });
    if (mia !== this.lectura || this.ref.cerrada) return;
    this.documentosListos.set(true);
    if (!r.ok) {
      this.errorDocumentos.set(r.error);
      return;
    }
    const docs = documentosAplicables(r.valor.datos, proveedor);
    this.documentos.set(docs);
    // Un documento que se saldó mientras tanto ya no se ofrece; lo demás capturado se conserva.
    const elegido = this.documentoId();
    if (elegido && !docs.some((d) => d.id === elegido)) this.documentoId.set(null);
  }

  private async leerSaldo(): Promise<void> {
    const r = await this.api.obtenerSaldoFavorProveedor(this.saldo().id);
    if (r.ok && !this.ref.cerrada) this.saldo.set(r.valor);
  }

  private validar(): PeticionDeAplicarSaldoFavorProveedor | null {
    this.error.set(null);
    this.saldoDelError.set(null);
    const documento = this.documentoId();
    this.errorDocumento.set(documento ? null : 'Elija el documento por pagar.');
    const texto = this.importeTexto();
    const importe = leerImporte(texto);
    const valido = importe !== null && esMayor(importe, 0);
    this.errorImporte.set(
      valido
        ? null
        : texto.includes(',')
          ? MENSAJE_COMA
          : 'Escriba el importe en pesos, mayor que cero, con punto decimal.',
    );
    if (!documento || !valido) return null;
    return {
      operacionId: this.operacionId,
      saldoFavorId: this.saldo().id,
      documentoPorPagarId: documento,
      importe: importe as number,
    };
  }

  protected async aplicar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.bloqueado() || !tienePermiso(this.sesion.permisos(), PERMISOS_FIN.cxpAdministrar))
      return;
    const cuerpo = this.validar();
    if (!cuerpo) return;
    await this.resolver(
      await this.operacion.enviar(() =>
        this.envio.enviar(null, (k) => this.api.aplicarSaldoFavorProveedor(cuerpo, k)),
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
    if (this.ref.cerrada) return;
    if (e.destino === 'por-confirmar') return;
    const r = e.resultado;
    if (r.ok) {
      this.notificaciones.mostrar(
        `Se aplicaron ${importeFin(r.valor.importe)} a ${r.valor.folioProveedor}`,
      );
      this.ref.cerrar(true);
      return;
    }
    if (r.error.codigo === 'fin.saldo_favor_proveedor.ya_registrado') {
      // Mismo `operacionId`: ya quedó registrada. No se vuelve a mandar; se enseña lo que hay.
      const a = r.error.cuerpo?.['aplicacion'] as AplicacionDeSaldoFavorProveedor | undefined;
      this.notificaciones.mostrar(
        a
          ? `Esa aplicación ya estaba registrada: ${importeFin(a.importe)} a ${a.folioProveedor}`
          : 'Esa aplicación ya estaba registrada',
      );
      this.ref.cerrar(true);
      return;
    }
    // Un 422 no cierra ni borra lo capturado: se dice y se vuelve a leer lo que cambió.
    this.error.set(r.error);
    const s = r.error.cuerpo?.['saldo'];
    this.saldoDelError.set(typeof s === 'number' ? s : null);
    if (r.error.codigo === 'fin.saldo_favor_proveedor.insuficiente') await this.leerSaldo();
    if (r.error.codigo === 'fin.por_pagar.excede_saldo') await this.leerDocumentos();
  }

  private avisarTarde(destino: 'aplicado' | 'no-aplicado' | 'por-confirmar'): void {
    const estado = this.sesion.estado();
    if (estado === 'sin-sesion' || estado === 'terminal-no-autorizada') return;
    if (this.sesion.usuario() !== this.usuario) return;
    this.notificaciones.mostrar(
      destino === 'aplicado'
        ? 'La aplicación que usted cerró sí quedó registrada.'
        : destino === 'no-aplicado'
          ? 'La aplicación que usted cerró no se registró.'
          : 'No sabemos si la aplicación que usted cerró quedó registrada: revise el saldo a favor.',
    );
  }
}
