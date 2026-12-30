import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { SesionServicio } from '@nucleo';
import { esIgual, esMayor, sumar } from '@nucleo/comun/decimal';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { MENSAJE_COMA, leerImporte } from '@nucleo/comun/importe';
import type { ErrorDeApi, ResultadoApi } from '@nucleo/comun/llamar-api';
import { FinanzasServicio } from '@nucleo/finanzas';
import {
  Aviso,
  Boton,
  Campo,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { Selector } from '@ui/pesados';
import { operacionEnDialogo } from '@ui/superposicion/operacion-en-dialogo';
import { CampoFecha } from '../administracion/compartido/campo-fecha';
import { confirmar } from '../administracion/compartido/confirmacion';
import { SelectorTercero } from '../compras/selector-tercero';
import { aFechaIso } from '../ter-cat/comun';
import {
  DocumentoPorPagar,
  MENSAJE_SIN_FORMAS_DE_PAGO,
  PagoProveedor,
  PagosProveedorServicio,
  PeticionDePagoProveedor,
  PorPagarServicio,
  TIPO_DE_FORMA_DE_PAGO_PROVEEDOR,
  importeFin,
} from './comun-fin';

const MENSAJE_FECHA = 'Escriba una fecha real con el formato AAAA-MM-DD, por ejemplo 2026-12-31.';
type Escritura = ResultadoApi<PagoProveedor>;

/**
 * Registrar un pago a un proveedor (SPEC-FIN-002 §5.2, US-FIN-011; BR-FIN-003). **No mueve caja ni banco** (DN-18 A). Sin
 * reparto el servidor aplica a lo más antiguo; si se escribe cuánto va a cada documento, la suma debe ser el importe. No hay
 * excedente ni anticipo. El `pagoId` se fija al abrir: un reintento o un 409 `ya_registrado` son el mismo pago. La forma de pago
 * sale del catálogo de motivos, sin semilla: vacío se dice y no deja guardar.
 */
@Component({
  selector: 'app-pago-proveedor-formulario',
  imports: [Aviso, Boton, Campo, CampoFecha, Selector, SelectorTercero],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          @if (adeudo() !== null) {
            Se debe al proveedor: {{ importe(adeudo() ?? 0) }}.
          }
        </ui-aviso>
      }
      @if (porConfirmar()) {
        <ui-aviso tono="advertencia" data-por-confirmar>
          No sabemos si el pago quedó registrado. Reintente: se vuelve a enviar exactamente lo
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
      @if (errorFormas(); as e) {
        <ui-aviso tono="peligro" data-error-formas>{{ e.mensaje }}</ui-aviso>
      } @else if (sinFormas()) {
        <ui-aviso tono="advertencia" data-sin-formas>{{ mensajeSinFormas }}</ui-aviso>
      }
      <app-selector-tercero etiqueta="Proveedor" rol="proveedor" [(valor)]="proveedorId" />
      @if (errorProveedor()) {
        <ui-aviso tono="peligro" data-error-proveedor>{{ errorProveedor() }}</ui-aviso>
      }
      <ui-selector
        etiqueta="Forma de pago"
        marcador="Elija una forma de pago"
        [opciones]="opcionesFormas()"
        [error]="errorForma()"
        [deshabilitado]="bloqueado()"
        [(valor)]="formaId"
      />
      <ui-campo
        etiqueta="Importe del pago (pesos, con punto decimal)"
        [(valor)]="importeTexto"
        [error]="errorImporte()"
        [deshabilitado]="bloqueado()"
      />
      <app-campo-fecha
        etiqueta="Fecha del pago (AAAA-MM-DD; vacía es hoy)"
        [(valor)]="fechaPago"
        [error]="errorFecha()"
        [deshabilitado]="bloqueado()"
      />
      <ui-campo
        etiqueta="Referencia (opcional)"
        [(valor)]="referencia"
        [deshabilitado]="bloqueado()"
      />
      <ui-campo
        etiqueta="Observaciones (opcional)"
        [(valor)]="observaciones"
        [deshabilitado]="bloqueado()"
      />

      @if (proveedorId()) {
        <h3>Documentos abiertos</h3>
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
        } @else {
          <p class="texto">
            Sin escribir nada, el pago se aplica a lo más antiguo. Para elegir, escriba cuánto va a
            cada documento: la suma debe ser el importe del pago.
          </p>
          @for (d of documentos(); track d.id) {
            <ui-campo
              [etiqueta]="
                'A ' +
                d.folioProveedor +
                ' (vence ' +
                d.vence.slice(0, 10) +
                ', saldo ' +
                importe(d.saldo) +
                ')'
              "
              [valor]="reparto()[d.id] ?? ''"
              [error]="erroresDeReparto()[d.id] ?? null"
              [deshabilitado]="bloqueado()"
              (valorChange)="poner(d.id, $event)"
            />
          }
        }
      }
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
        <button
          uiBoton
          type="submit"
          variante="primario"
          data-guardar
          [disabled]="bloqueado() || sinFormas()"
        >
          Registrar pago
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PagoProveedorFormulario {
  private readonly api = inject(PagosProveedorServicio);
  private readonly porPagar = inject(PorPagarServicio);
  private readonly finanzas = inject(FinanzasServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly usuario = this.sesion.usuario();
  /** Fijo al abrir: el reintento es el mismo pago. */
  private readonly pagoId = uuidV7();
  protected readonly mensajeSinFormas = MENSAJE_SIN_FORMAS_DE_PAGO;

  protected readonly proveedorId = signal<string | null>(null);
  protected readonly formaId = signal<string | null>(null);
  protected readonly importeTexto = signal('');
  protected readonly fechaPago = signal('');
  protected readonly referencia = signal('');
  protected readonly observaciones = signal('');
  protected readonly reparto = signal<Readonly<Record<string, string>>>({});
  protected readonly documentos = signal<readonly DocumentoPorPagar[]>([]);
  protected readonly documentosListos = signal(false);
  protected readonly errorDocumentos = signal<ErrorDeApi | null>(null);
  protected readonly formas = signal<readonly { id: string; descripcion: string; clave: string }[]>(
    [],
  );
  protected readonly formasListas = signal(false);
  protected readonly errorFormas = signal<ErrorDeApi | null>(null);
  protected readonly errorProveedor = signal<string | null>(null);
  protected readonly errorForma = signal<string | null>(null);
  protected readonly errorImporte = signal<string | null>(null);
  protected readonly errorFecha = signal<string | null>(null);
  protected readonly erroresDeReparto = signal<Readonly<Record<string, string>>>({});
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly adeudo = signal<number | null>(null);

  protected readonly opcionesFormas = computed(() =>
    this.formas().map((f) => ({ valor: f.id, etiqueta: f.descripcion || f.clave })),
  );
  protected readonly sinFormas = computed(
    () => this.formasListas() && this.errorFormas() === null && this.formas().length === 0,
  );

  protected readonly envio = new EnvioCongelado<null, Escritura>();
  protected readonly porConfirmar = this.envio.porConfirmar;
  protected readonly operacion = operacionEnDialogo(this.ref, {
    confirmarCierre: () =>
      confirmar(this.superposicion, {
        titulo: 'Pago sin confirmar',
        mensaje:
          'El pago pudo quedar registrado. Si cierra, revise la lista de pagos antes de repetirlo. ¿Cerrar de todos modos?',
        textoConfirmar: 'Cerrar sin confirmar',
        destructiva: true,
      }),
    sinRespuesta: () => this.envio.porConfirmar(),
    alDescartar: () =>
      !this.hayCaptura()
        ? true
        : confirmar(this.superposicion, {
            titulo: 'Descartar el pago',
            mensaje: 'Usted capturó datos que no se han guardado. ¿Descartarlos?',
            textoConfirmar: 'Descartar',
            destructiva: true,
          }),
  });
  protected readonly bloqueado = computed(() => this.operacion.enVuelo() || this.porConfirmar());
  private lectura = 0;

  constructor() {
    void this.leerFormas();
    // Al cambiar de proveedor, sus documentos se leen de nuevo y el reparto anterior ya no vale.
    effect(() => {
      this.proveedorId();
      untracked(() => {
        this.reparto.set({});
        void this.leerDocumentos();
      });
    });
  }

  protected readonly importe = (n: number) => importeFin(n);

  private hayCaptura(): boolean {
    return (
      !!this.proveedorId() ||
      !!this.formaId() ||
      this.importeTexto().trim() !== '' ||
      this.referencia().trim() !== '' ||
      this.observaciones().trim() !== ''
    );
  }

  private async leerFormas(): Promise<void> {
    const r = await this.finanzas.listarMotivos(TIPO_DE_FORMA_DE_PAGO_PROVEEDOR);
    this.formasListas.set(true);
    if (r.ok) this.formas.set(r.valor);
    else this.errorFormas.set(r.error);
  }

  protected async leerDocumentos(): Promise<void> {
    const mia = ++this.lectura;
    const proveedor = this.proveedorId();
    this.documentos.set([]);
    this.documentosListos.set(false);
    this.errorDocumentos.set(null);
    if (!proveedor) return;
    const r = await this.porPagar.listar({
      pagina: 1,
      tamano: 200,
      proveedorId: proveedor,
      estado: 'abierto',
    });
    if (mia !== this.lectura || this.ref.cerrada) return;
    this.documentosListos.set(true);
    if (r.ok) this.documentos.set(r.valor.datos);
    else this.errorDocumentos.set(r.error);
  }

  protected poner(id: string, texto: string): void {
    this.reparto.update((r) => ({ ...r, [id]: texto }));
  }

  private validar(): PeticionDePagoProveedor | null {
    this.error.set(null);
    this.adeudo.set(null);
    const proveedor = this.proveedorId();
    this.errorProveedor.set(proveedor ? null : 'Elija al proveedor.');
    this.errorForma.set(this.formaId() ? null : 'Elija la forma de pago.');
    const texto = this.importeTexto();
    const importe = leerImporte(texto);
    this.errorImporte.set(
      importe !== null && importe > 0
        ? null
        : texto.includes(',')
          ? MENSAJE_COMA
          : 'Escriba el importe en pesos, mayor que cero, con punto decimal.',
    );
    const fecha = this.fechaPago().trim();
    this.errorFecha.set(fecha === '' || aFechaIso(fecha) !== null ? null : MENSAJE_FECHA);

    const errores: Record<string, string> = {};
    const partes: { documentoPorPagarId: string; importe: number }[] = [];
    for (const d of this.documentos()) {
      const t = (this.reparto()[d.id] ?? '').trim();
      if (t === '') continue;
      const n = leerImporte(t);
      if (n === null || n <= 0)
        errores[d.id] = t.includes(',')
          ? MENSAJE_COMA
          : 'Escriba un importe mayor que cero, con punto decimal.';
      else if (esMayor(n, d.saldo))
        errores[d.id] = `No puede ser mayor que su saldo (${importeFin(d.saldo)}).`;
      else partes.push({ documentoPorPagarId: d.id, importe: n });
    }
    if (importe !== null && partes.length > 0 && Object.keys(errores).length === 0) {
      const suma = partes.reduce((s, p) => sumar(s, p.importe), 0);
      if (!esIgual(suma, importe)) {
        this.errorImporte.set(
          `Lo repartido (${importeFin(suma)}) debe ser igual al importe del pago (${importeFin(importe)}).`,
        );
      }
    }
    this.erroresDeReparto.set(errores);
    if (
      !proveedor ||
      !this.formaId() ||
      importe === null ||
      importe <= 0 ||
      this.errorImporte() ||
      this.errorFecha() ||
      Object.keys(errores).length > 0
    )
      return null;
    const referencia = this.referencia().trim();
    const observaciones = this.observaciones().trim();
    return {
      pagoId: this.pagoId,
      proveedorId: proveedor,
      ...(fecha ? { fechaPago: fecha } : {}),
      formaPagoId: this.formaId() as string,
      ...(referencia ? { referencia } : {}),
      importe,
      ...(partes.length > 0 ? { aplicaciones: partes } : {}),
      ...(observaciones ? { observaciones } : {}),
    };
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.bloqueado() || this.sinFormas()) return;
    const cuerpo = this.validar();
    if (!cuerpo) return;
    await this.resolver(
      await this.operacion.enviar(() =>
        this.envio.enviar(null, (k) => this.api.registrar(cuerpo, k)),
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
      this.notificaciones.mostrar(`Pago ${r.valor.folio} registrado`);
      this.ref.cerrar(true);
      return;
    }
    if (r.error.codigo === 'fin.pago_proveedor.ya_registrado') {
      // Mismo `pagoId`: ya quedó registrado. No se vuelve a mandar.
      this.notificaciones.mostrar('Ese pago ya estaba registrado');
      this.ref.cerrar(true);
      return;
    }
    this.error.set(r.error);
    const a = r.error.cuerpo?.['adeudo'];
    this.adeudo.set(typeof a === 'number' ? a : null);
    if (r.error.codigo === 'fin.pago_proveedor.excede_saldo') await this.leerDocumentos();
  }

  private avisarTarde(destino: 'aplicado' | 'no-aplicado' | 'por-confirmar'): void {
    const estado = this.sesion.estado();
    if (estado === 'sin-sesion' || estado === 'terminal-no-autorizada') return;
    if (this.sesion.usuario() !== this.usuario) return;
    this.notificaciones.mostrar(
      destino === 'aplicado'
        ? 'El pago que usted cerró sí quedó registrado.'
        : destino === 'no-aplicado'
          ? 'El pago que usted cerró no se registró.'
          : 'No sabemos si el pago que usted cerró quedó registrado: revise la lista.',
    );
  }
}
