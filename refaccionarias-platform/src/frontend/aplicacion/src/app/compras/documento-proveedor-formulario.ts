import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { leerDecimal, restar, sumar } from '@nucleo/comun/decimal';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import { uuidV7 } from '@nucleo/comun/identificadores';
import type { ResultadoApi } from '@nucleo/comun/llamar-api';
import { ComprasServicio } from '@nucleo/compras';
import {
  Aviso,
  Boton,
  Campo,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';
import { operacionEnDialogo } from '@ui/superposicion/operacion-en-dialogo';
import { confirmar } from '../administracion/compartido/confirmacion';
import { PREGUNTA_DE_DESCARTE, capturaDeLaSesion } from '../inventarios/captura-sesion';
import { esFecha, importe } from '../inventarios/comun-inv';
import { AVISO_TOLERANCIA, ETIQUETA_DE_TIPO } from './documento-proveedor-comun';
import { DocumentoProveedorDetalle } from './documento-proveedor-detalle';
import { DocumentosProveedorServicio } from './documento-proveedor.servicio';
import type {
  DatosDeDocumentoNuevo,
  DocumentoProveedor,
  TipoDeDocumento,
  TipoDeOrigen,
} from './documento-proveedor.servicio';
import { esYaRegistrada } from './operacion';
import { PERMISOS_COM } from './permisos';
import { SelectorTercero } from './selector-tercero';

type Respuesta = ResultadoApi<DocumentoProveedor>;

interface OrigenOfrecido {
  readonly id: string;
  readonly texto: string;
  /** Importe recibido o a favor; solo con `cat.costo.consultar`. */
  readonly referencia?: number;
}

const TIPOS: OpcionSelector[] = (Object.keys(ETIQUETA_DE_TIPO) as TipoDeDocumento[]).map((t) => ({
  valor: t,
  etiqueta: ETIQUETA_DE_TIPO[t],
}));

const TIPO_DE_ORIGEN: Readonly<Record<TipoDeDocumento, TipoDeOrigen>> = {
  factura: 'com.recepcion',
  notaCredito: 'com.devolucion',
};

/** Importe en pesos: sin coma y con a lo más dos decimales (el sistema no calcula impuestos, DN-10). */
const aImporte = (texto: string): number | null =>
  /^\d+(\.\d{1,2})?$/.test(texto.trim()) ? leerDecimal(texto) : null;

/**
 * Alta de un documento del proveedor (IT-470; SPEC-COM-002 §5.4, US-COM-017). La factura liga recepciones sin documento y
 * la nota de crédito liga devoluciones del mismo proveedor. Subtotal e impuestos se capturan tal como dice el papel; el
 * total es su suma exacta. La diferencia contra lo recibido (solo con `cat.costo.consultar`) es informativa: si pasa de la
 * tolerancia el servidor responde 428 y lo atiende el interceptor (reenvía con `autorizacionId` y la misma clave).
 * Con la respuesta perdida el envío queda congelado y se repite igual (L27); un 409 «ya registrada» es un éxito.
 */
@Component({
  selector: 'app-documento-proveedor-formulario',
  imports: [Aviso, Boton, Campo, Selector, SelectorTercero],
  template: `
    <form
      class="formulario"
      novalidate
      (submit)="registrar($event)"
      (keydown.enter)="sinEnvioImplicito($event)"
    >
      @if (!puedeCapturar()) {
        <ui-aviso tono="advertencia" data-sin-permiso>
          Para registrar un documento del proveedor necesitas el permiso correspondiente.
        </ui-aviso>
      } @else {
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            @if (existenteId(); as id) {
              <button uiBoton type="button" data-abrir-existente (click)="abrirExistente(id)">
                Abrir el documento existente
              </button>
            }
          </ui-aviso>
        }
        @if (envio.porConfirmar()) {
          <ui-aviso
            tono="advertencia"
            titulo="No sabemos si el documento quedó registrado"
            data-por-confirmar
          >
            No se recibió respuesta. No lo captures de nuevo: reintenta con los mismos datos.
            <button
              uiBoton
              type="button"
              variante="primario"
              data-reintentar
              (click)="reintentar()"
            >
              Reintentar con los mismos datos
            </button>
          </ui-aviso>
        }
        <ui-selector
          etiqueta="Tipo de documento"
          [opciones]="tipos"
          [deshabilitado]="bloqueado()"
          [valor]="tipo()"
          (valorChange)="elegirTipo($event)"
        />
        <app-selector-tercero
          etiqueta="Proveedor"
          [error]="errorProveedor()"
          [valor]="proveedorId()"
          (valorChange)="elegirProveedor($event)"
        />
        <ui-campo
          etiqueta="Folio del proveedor"
          [(valor)]="folio"
          [error]="errorFolio()"
          [deshabilitado]="bloqueado()"
        />
        <ui-campo
          etiqueta="Fecha del documento (AAAA-MM-DD)"
          [(valor)]="fechaDocumento"
          [error]="errorFecha()"
          [deshabilitado]="bloqueado()"
        />
        @if (tipo() === 'factura') {
          <ui-campo
            etiqueta="Vence (AAAA-MM-DD)"
            [(valor)]="vence"
            [error]="errorVence()"
            [deshabilitado]="bloqueado()"
          />
        }
        <ui-campo
          etiqueta="Subtotal"
          [(valor)]="subtotalTexto"
          [error]="errorSubtotal()"
          [deshabilitado]="bloqueado()"
        />
        <ui-campo
          etiqueta="Impuestos (escribe 0 si no hay)"
          [(valor)]="impuestosTexto"
          [error]="errorImpuestos()"
          [deshabilitado]="bloqueado()"
        />
        <p data-total>Total: {{ total() }}</p>
        <ui-campo
          etiqueta="Observaciones (opcional)"
          [(valor)]="observaciones"
          [deshabilitado]="bloqueado()"
        />
        <section class="seccion" aria-labelledby="titulo-origenes-documento">
          <h3 id="titulo-origenes-documento">
            {{ tipo() === 'factura' ? 'Recepciones sin documento' : 'Devoluciones del proveedor' }}
          </h3>
          @if (!proveedorId()) {
            <p class="ayuda" data-elige-proveedor>Elige el proveedor para ver sus orígenes.</p>
          } @else if (cargandoOrigenes()) {
            <p role="status" data-cargando-origenes>Leyendo…</p>
          } @else if (fallaOrigenes(); as f) {
            <p class="ayuda" role="alert" data-error-origenes>{{ f }}</p>
          } @else if (ofrecidos().length === 0) {
            <p class="ayuda" data-sin-origenes>No hay con qué ligar este documento.</p>
          } @else {
            <ul class="lista-simple" data-origenes>
              @for (o of ofrecidos(); track o.id) {
                <li>
                  <label>
                    <input
                      type="checkbox"
                      data-origen
                      [checked]="elegidos().has(o.id)"
                      [disabled]="bloqueado()"
                      (change)="alternar(o.id)"
                    />
                    {{ o.texto }}
                  </label>
                </li>
              }
            </ul>
          }
          @if (errorOrigenes(); as e) {
            <p class="ayuda" role="alert" data-error-seleccion>{{ e }}</p>
          }
          @if (referencia() !== null) {
            <p data-referencia>
              {{ tipo() === 'factura' ? 'Importe recibido' : 'Importe devuelto' }}:
              {{ imp(referencia()) }}
            </p>
            @if (diferencia() !== null) {
              <p data-diferencia>Diferencia contra el subtotal: {{ imp(diferencia()) }}</p>
              <p class="ayuda" data-aviso-tolerancia>{{ tolerancia }}</p>
            }
          }
        </section>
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
        @if (puedeCapturar()) {
          <button
            uiBoton
            type="submit"
            variante="primario"
            data-registrar
            [disabled]="bloqueado()"
          >
            Registrar documento
          </button>
        }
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
export class DocumentoProveedorFormulario {
  private readonly api = inject(DocumentosProveedorServicio);
  private readonly apiCompras = inject(ComprasServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  protected readonly ref = inject<RefSuperposicion<DocumentoProveedor | false>>(RefSuperposicion);
  /** Un identificador por captura: la base impide repetirlo aunque cambie la clave de idempotencia. */
  private readonly documentoId = uuidV7();
  protected readonly envio = new EnvioCongelado<null, Respuesta>();
  protected readonly operacion = operacionEnDialogo(this.ref, {
    confirmarCierre: () =>
      confirmar(this.superposicion, {
        titulo: 'Documento sin confirmar',
        mensaje:
          'El documento pudo quedar registrado. Si cierras, revisa la lista antes de capturarlo otra vez.',
        textoConfirmar: 'Cerrar sin confirmar',
      }),
    sinRespuesta: () => this.envio.porConfirmar(),
    alDescartar: () =>
      this.hayCaptura() ? confirmar(this.superposicion, PREGUNTA_DE_DESCARTE) : true,
  });

  protected readonly tipos = TIPOS;
  protected readonly tolerancia = AVISO_TOLERANCIA;
  protected readonly puedeCapturar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_COM.documentoProveedor),
  );
  protected readonly tipo = signal<TipoDeDocumento>('factura');
  protected readonly proveedorId = signal<string | null>(null);
  protected readonly folio = signal('');
  protected readonly fechaDocumento = signal('');
  protected readonly vence = signal('');
  protected readonly subtotalTexto = signal('');
  protected readonly impuestosTexto = signal('');
  protected readonly observaciones = signal('');
  protected readonly ofrecidos = signal<readonly OrigenOfrecido[]>([]);
  protected readonly elegidos = signal<ReadonlySet<string>>(new Set());
  protected readonly cargandoOrigenes = signal(false);
  protected readonly fallaOrigenes = signal<string | null>(null);
  protected readonly errorProveedor = signal<string | null>(null);
  protected readonly errorFolio = signal<string | null>(null);
  protected readonly errorFecha = signal<string | null>(null);
  protected readonly errorVence = signal<string | null>(null);
  protected readonly errorSubtotal = signal<string | null>(null);
  protected readonly errorImpuestos = signal<string | null>(null);
  protected readonly errorOrigenes = signal<string | null>(null);
  protected readonly error = signal<{ mensaje: string; cuerpo?: Readonly<Record<string, unknown>> } | null>(
    null,
  );
  /** Con un envío sin confirmar no se edita nada: se repite ese mismo envío. */
  protected readonly bloqueado = computed(
    () => this.envio.porConfirmar() || this.operacion.enVuelo(),
  );
  private numero = 0;
  protected imp = importe;

  protected readonly subtotal = computed(() => aImporte(this.subtotalTexto()));
  protected readonly impuestos = computed(() => aImporte(this.impuestosTexto()));
  /** Suma exacta de subtotal e impuestos; sin los dos válidos no hay total. */
  protected readonly total = computed(() => {
    const s = this.subtotal();
    const i = this.impuestos();
    return s === null || i === null ? '' : importe(sumar(s, i));
  });
  /** Suma de lo ligado, solo si el servidor mandó el importe de cada origen (con `cat.costo.consultar`). */
  protected readonly referencia = computed<number | null>(() => {
    const e = this.elegidos();
    if (e.size === 0) return null;
    let t = 0;
    for (const o of this.ofrecidos()) {
      if (!e.has(o.id)) continue;
      if (o.referencia === undefined) return null;
      t = sumar(t, o.referencia);
    }
    return t;
  });
  protected readonly diferencia = computed<number | null>(() => {
    const r = this.referencia();
    const s = this.subtotal();
    return r === null || s === null ? null : restar(s, r);
  });
  protected readonly existenteId = computed(() => {
    const id = this.error()?.cuerpo?.['documentoId'];
    return typeof id === 'string' ? id : null;
  });

  private readonly hayCaptura = () =>
    this.envio.porConfirmar() ||
    this.folio().trim() !== '' ||
    this.subtotalTexto().trim() !== '' ||
    this.elegidos().size > 0 ||
    this.proveedorId() !== null;

  constructor() {
    capturaDeLaSesion(this.hayCaptura, () => {
      this.folio.set('');
      this.subtotalTexto.set('');
      this.impuestosTexto.set('');
      this.elegidos.set(new Set());
      this.proveedorId.set(null);
      this.envio.descartar();
    });
  }

  protected elegirTipo(t: string | null): void {
    this.tipo.set(t === 'notaCredito' ? 'notaCredito' : 'factura');
    this.elegidos.set(new Set());
    this.errorOrigenes.set(null);
    void this.cargarOrigenes();
  }

  protected elegirProveedor(id: string | null): void {
    this.proveedorId.set(id);
    this.elegidos.set(new Set());
    this.errorOrigenes.set(null);
    void this.cargarOrigenes();
  }

  protected alternar(id: string): void {
    this.elegidos.update((s) => {
      const n = new Set(s);
      if (n.has(id)) n.delete(id);
      else n.add(id);
      return n;
    });
  }

  private async cargarOrigenes(): Promise<void> {
    const proveedor = this.proveedorId();
    const mio = ++this.numero;
    this.ofrecidos.set([]);
    this.fallaOrigenes.set(null);
    if (!proveedor) return;
    this.cargandoOrigenes.set(true);
    if (this.tipo() === 'factura') {
      const r = await this.api.recepcionesSinDocumento(proveedor);
      if (mio !== this.numero) return;
      this.cargandoOrigenes.set(false);
      if (r.ok) {
        this.ofrecidos.set(
          r.valor.datos.map((x) => ({
            id: x.id,
            texto: `${x.folio} · compra ${x.compraFolio}${x.importeRecibido === undefined ? '' : ' · ' + importe(x.importeRecibido)}`,
            ...(x.importeRecibido === undefined ? {} : { referencia: x.importeRecibido }),
          })),
        );
      } else this.fallaOrigenes.set(r.error.mensaje);
    } else {
      // No hay lista de devoluciones sin documento: el servidor rechaza la que ya tiene uno (origen_ya_documentado).
      const r = await this.apiCompras.listarDevoluciones({
        pagina: 1,
        tamano: 50,
        proveedorId: proveedor,
      });
      if (mio !== this.numero) return;
      this.cargandoOrigenes.set(false);
      if (r.ok) {
        this.ofrecidos.set(
          r.valor.datos.map((x) => ({
            id: x.id,
            texto: `${x.folio} · recepción ${x.recepcionFolio}${x.importeAFavor === undefined ? '' : ' · ' + importe(x.importeAFavor)}`,
            ...(x.importeAFavor === undefined ? {} : { referencia: x.importeAFavor }),
          })),
        );
      } else this.fallaOrigenes.set(r.error.mensaje);
    }
  }

  /** Enter en un campo nunca envía el formulario: registrar es solo por su botón. */
  protected sinEnvioImplicito(evento: Event): void {
    if (evento.target instanceof HTMLInputElement) evento.preventDefault();
  }

  protected abrirExistente(id: string): void {
    this.superposicion.abrirPanel<boolean, { id: string }>(DocumentoProveedorDetalle, {
      titulo: 'Documento existente',
      datos: { id },
      ancho: 'amplio',
    });
  }

  protected async registrar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.bloqueado() || !this.puedeCapturar()) return;
    this.error.set(null);
    this.errorProveedor.set(null);
    this.errorFolio.set(null);
    this.errorFecha.set(null);
    this.errorVence.set(null);
    this.errorSubtotal.set(null);
    this.errorImpuestos.set(null);
    this.errorOrigenes.set(null);
    const tipo = this.tipo();
    const proveedor = this.proveedorId();
    const folio = this.folio().trim();
    const fecha = this.fechaDocumento().trim();
    const vence = this.vence().trim();
    const subtotal = this.subtotal();
    const impuestos = this.impuestos();
    if (!proveedor) this.errorProveedor.set('Elige el proveedor.');
    if (!folio) this.errorFolio.set('Escribe el folio del documento del proveedor.');
    if (!esFecha(fecha)) this.errorFecha.set('Escribe la fecha como AAAA-MM-DD.');
    if (tipo === 'factura' && !esFecha(vence)) this.errorVence.set('Escribe el vencimiento como AAAA-MM-DD.');
    if (subtotal === null)
      this.errorSubtotal.set('Escribe el subtotal con punto decimal y a lo más dos decimales.');
    if (impuestos === null)
      this.errorImpuestos.set('Escribe los impuestos con punto decimal (0 si no hay).');
    if (this.elegidos().size === 0)
      this.errorOrigenes.set(
        tipo === 'factura' ? 'Elige al menos una recepción.' : 'Elige al menos una devolución.',
      );
    if (
      !proveedor ||
      !folio ||
      !esFecha(fecha) ||
      (tipo === 'factura' && !esFecha(vence)) ||
      subtotal === null ||
      impuestos === null ||
      this.elegidos().size === 0
    )
      return;
    const observaciones = this.observaciones().trim();
    const cuerpo: DatosDeDocumentoNuevo = {
      documentoId: this.documentoId,
      tipo,
      proveedorId: proveedor,
      folioProveedor: folio,
      fechaDocumento: fecha,
      ...(tipo === 'factura' ? { vence } : {}),
      subtotal,
      impuestos,
      origenes: [...this.elegidos()].map((id) => ({ tipo: TIPO_DE_ORIGEN[tipo], id })),
      ...(observaciones ? { observaciones } : {}),
    };
    await this.enviar(() => this.envio.enviar(null, (k) => this.api.registrar(cuerpo, k)));
  }

  protected async reintentar(): Promise<void> {
    await this.enviar(() => this.envio.reintentar());
  }

  private async enviar(
    hacer: () => ReturnType<EnvioCongelado<null, Respuesta>['enviar']>,
  ): Promise<void> {
    const e = await this.operacion.enviar(hacer);
    if (!e) return;
    // Cerrado en vuelo: la lista ya se releyó; aquí no se toca nada ni se avisa sobre otra sesión.
    if (this.operacion.soltada() || this.ref.cerrada) {
      if (this.operacion.soltada() && e.destino === 'aplicado')
        this.notificaciones.mostrar('El documento que cerraste sí quedó registrado.');
      return;
    }
    if (e.destino === 'por-confirmar') return;
    const r = e.resultado;
    if (r.ok) {
      this.terminar(r.valor);
      return;
    }
    // «Ya estaba registrado»: un envío anterior sí llegó. Es un éxito, no un error.
    if (esYaRegistrada(r.error.codigo)) {
      const leido = await this.api.obtener(this.documentoId);
      if (leido.ok) this.terminar(leido.valor);
      else {
        this.notificaciones.mostrar('El documento quedó registrado');
        this.ref.cerrar(false);
      }
      return;
    }
    this.error.set(r.error);
  }

  private terminar(d: DocumentoProveedor): void {
    this.notificaciones.mostrar(`Documento ${d.folioProveedor} registrado`);
    this.elegidos.set(new Set());
    this.ref.cerrar(d);
  }
}
