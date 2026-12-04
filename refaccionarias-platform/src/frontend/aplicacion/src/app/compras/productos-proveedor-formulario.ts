import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { IntentoLogico } from '@nucleo';
import { ComprasServicio } from '@nucleo/compras';
import type {
  CambioDeProductoProveedor,
  DatosDeProductoProveedorNuevo,
  ErrorDeApi,
  ProductoProveedor,
  ResultadoApi,
} from '@nucleo/compras';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { SelectorConcepto } from '../catalogo/selector-concepto';
import { soloCambios } from '../ter-cat/comun';
import { SelectorTercero } from './selector-tercero';

interface Captura {
  readonly codigoProveedor: string | null;
  readonly esPrincipal: boolean;
  readonly activo: boolean;
}

const NOMBRES: Readonly<Record<keyof Captura, string>> = {
  codigoProveedor: 'el código del proveedor',
  esPrincipal: 'si es el proveedor principal',
  activo: 'si está activo',
};

const capturaDe = (p: ProductoProveedor): Captura => ({
  codigoProveedor: p.codigoProveedor ?? null,
  esPrincipal: p.esPrincipal,
  activo: p.activo,
});

/** Sin respuesta, o con el servidor fallando, no se sabe si se guardó (L27). */
const incierto = (e: ErrorDeApi) =>
  e.clase === 'sin-red' || e.clase === 'servidor' || e.codigo === 'core.idempotencia.en_proceso';

/**
 * Alta y edición de un producto por proveedor (IT-116; SPEC-COM-001 §5.1, FR-COM-001). Proveedor y producto no se cambian;
 * no se borra: se desactiva. Con la respuesta perdida la captura queda congelada y solo sale el mismo envío con la misma
 * clave. Un 409 de versión no se reenvía: se vuelve a leer y la persona confirma sobre lo nuevo.
 */
@Component({
  selector: 'app-producto-proveedor-formulario',
  imports: [Aviso, Boton, Campo, SelectorConcepto, SelectorTercero],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      @if (congelado()) {
        <ui-aviso tono="advertencia" data-incierto>
          No se sabe si se guardó. Reintenta: se repite el mismo envío y no se duplica.
        </ui-aviso>
      }
      @if (aviso(); as a) {
        <ui-aviso tono="advertencia" data-releido>{{ a }}</ui-aviso>
      }
      @if (base(); as p) {
        <p data-identidad>{{ p.proveedor.nombre }} — {{ p.codigo }} · {{ p.nombre }}</p>
      }
      <fieldset class="formulario" [disabled]="congelado()">
        @if (!base()) {
          <app-selector-tercero
            etiqueta="Proveedor"
            rol="proveedor"
            [(valor)]="proveedorId"
            [error]="errorProveedor()"
          />
          <app-selector-concepto
            etiqueta="Producto"
            [(valor)]="conceptoId"
            [error]="errorConcepto()"
          />
        }
        <ui-campo
          etiqueta="Código del proveedor (opcional)"
          [(valor)]="codigo"
          [error]="errorCodigo()"
        />
        <label class="casilla-fila">
          <input
            class="casilla"
            type="checkbox"
            data-principal
            [checked]="principal()"
            (change)="principal.set($any($event.target).checked)"
          />
          Proveedor principal de este producto (los demás quedan como alternos)
        </label>
        @if (base()) {
          <label class="casilla-fila">
            <input
              class="casilla"
              type="checkbox"
              data-activo
              [checked]="activo()"
              (change)="activo.set($any($event.target).checked)"
            />
            Activo
          </label>
        }
      </fieldset>
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar()">Cancelar</button>
        @if (porReleer()) {
          <button uiBoton type="button" variante="primario" data-releer (click)="releer()">
            Volver a leer
          </button>
        } @else {
          <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
            {{ congelado() ? 'Reintentar' : base() ? 'Guardar cambios' : 'Agregar' }}
          </button>
        }
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  styles: 'fieldset { border: 0; padding: 0; margin: 0; min-width: 0; }',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProductoProveedorFormulario {
  private readonly api = inject(ComprasServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<void>>(RefSuperposicion);
  private readonly datos = inject(DATOS_SUPERPOSICION) as { producto: ProductoProveedor | null };
  private readonly intento = new IntentoLogico();

  /** Lo último leído del servidor; `null` en el alta. */
  protected readonly base = signal(this.datos.producto);
  protected readonly proveedorId = signal<string | null>(null);
  protected readonly conceptoId = signal<string | null>(null);
  protected readonly codigo = signal(this.datos.producto?.codigoProveedor ?? '');
  protected readonly principal = signal(this.datos.producto?.esPrincipal ?? false);
  protected readonly activo = signal(this.datos.producto?.activo ?? true);
  protected readonly errorProveedor = signal<string | null>(null);
  protected readonly errorConcepto = signal<string | null>(null);
  protected readonly errorCodigo = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly aviso = signal<string | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly congelado = signal(false);
  protected readonly porReleer = signal(false);
  private envio: ((clave: string) => Promise<ResultadoApi<ProductoProveedor>>) | null = null;
  private cuerpo: unknown = null;
  /** La clave del último envío: la que se repite mientras siga congelado. */
  private clave = '';

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado() || this.porReleer()) return;
    if (!this.congelado() && !this.preparar()) return;
    const envio = this.envio;
    if (!envio) return;
    this.error.set(null);
    this.aviso.set(null);
    this.ocupado.set(true);
    const eraReintento = this.congelado();
    const r = eraReintento
      ? await envio(this.clave)
      : await this.intento.ejecutar(this.cuerpo, (k) => envio((this.clave = k)));
    this.ocupado.set(false);
    if (r.ok) {
      this.notificaciones.mostrar(this.base() ? 'Cambios guardados' : 'Producto agregado');
      this.ref.cerrar();
      return;
    }
    // Un envío congelado solo lo resuelve un 2xx, 409 o 422: un 401 o 403 al reintentar no dice si el primero se guardó.
    this.congelado.set(
      incierto(r.error) ||
        (this.congelado() && !['regla', 'conflicto', 'version'].includes(r.error.clase)),
    );
    // Resuelto el reintento (422 o 409), el siguiente envío es otra operación: clave nueva aunque el cuerpo sea igual.
    if (eraReintento && !this.congelado()) this.intento.terminar();
    if (r.error.clase === 'version') {
      await this.releer();
    } else {
      this.colocar(r.error);
    }
  }

  /** Valida y arma el envío. Devuelve falso si no hay nada que mandar. */
  private preparar(): boolean {
    this.errorProveedor.set(null);
    this.errorConcepto.set(null);
    this.errorCodigo.set(null);
    const codigo = this.codigo().trim();
    const p = this.base();
    if (!p) {
      const proveedorId = this.proveedorId();
      const conceptoId = this.conceptoId();
      this.errorProveedor.set(proveedorId ? null : 'Elige el proveedor.');
      this.errorConcepto.set(conceptoId ? null : 'Elige el producto.');
      if (!proveedorId || !conceptoId) return false;
      const cuerpo: DatosDeProductoProveedorNuevo = {
        proveedorId,
        conceptoId,
        ...(codigo ? { codigoProveedor: codigo } : {}),
        esPrincipal: this.principal(),
      };
      this.cuerpo = cuerpo;
      this.envio = (k) => this.api.crearProductoProveedor(cuerpo, k);
      return true;
    }
    const cambios = soloCambios(this.capturada(), capturaDe(p));
    if (Object.keys(cambios).length === 0) {
      this.aviso.set('No hay cambios que guardar.');
      return false;
    }
    const cuerpo: CambioDeProductoProveedor = { ...cambios, version: p.version };
    this.cuerpo = cuerpo;
    this.envio = (k) => this.api.cambiarProductoProveedor(p.id, cuerpo, k);
    return true;
  }

  private capturada(): Captura {
    return {
      codigoProveedor: this.codigo().trim() || null,
      esPrincipal: this.principal(),
      activo: this.activo(),
    };
  }

  /** Lee la versión vigente: lo que la persona no tocó toma lo nuevo; lo que sí, se conserva y, si chocan, se avisa. */
  protected async releer(): Promise<void> {
    const antes = this.base();
    if (!antes || this.ocupado()) return;
    this.ocupado.set(true);
    const r = await this.api.obtenerProductoProveedor(antes.id);
    this.ocupado.set(false);
    if (!r.ok) {
      this.porReleer.set(true);
      this.error.set(r.error);
      return;
    }
    this.porReleer.set(false);
    this.error.set(null);
    const previo = capturaDe(antes);
    const mio = this.capturada();
    const nuevo = capturaDe(r.valor);
    const chocan: string[] = [];
    const resultado = <K extends keyof Captura>(k: K): Captura[K] => {
      if (mio[k] === previo[k]) return nuevo[k];
      if (nuevo[k] !== previo[k] && nuevo[k] !== mio[k]) chocan.push(NOMBRES[k]);
      return mio[k];
    };
    this.codigo.set(resultado('codigoProveedor') ?? '');
    this.principal.set(resultado('esPrincipal'));
    this.activo.set(resultado('activo'));
    this.base.set(r.valor);
    this.aviso.set(
      'Otra persona cambió este registro. Se volvió a leer; revisa y confirma de nuevo.' +
        (chocan.length
          ? ` También cambió ${chocan.join(', ')}: se conserva lo que tú pusiste.`
          : ''),
    );
  }

  /** El error, en su campo cuando el código o el `detalle` dicen cuál es. */
  private colocar(e: ErrorDeApi): void {
    if (e.codigo === 'com.proveedor.no_valido' && !this.base()) {
      this.errorProveedor.set(e.mensaje);
    } else if (
      (e.codigo === 'com.concepto.inactivo' || e.codigo === 'BR-CAT-005') &&
      !this.base()
    ) {
      this.errorConcepto.set(e.mensaje);
    } else if (e.codigo === 'com.producto_proveedor.codigo_repetido') {
      this.errorCodigo.set(e.mensaje);
    } else {
      const detalle = e.cuerpo?.['detalle'];
      for (const d of Array.isArray(detalle)
        ? (detalle as { campo?: string; mensaje?: string }[])
        : []) {
        if (d.campo === 'codigoProveedor') this.errorCodigo.set(d.mensaje ?? e.mensaje);
        if (d.campo === 'conceptoId') this.errorConcepto.set(d.mensaje ?? e.mensaje);
        if (d.campo === 'proveedorId') this.errorProveedor.set(d.mensaje ?? e.mensaje);
      }
      this.error.set(e);
      return;
    }
    this.error.set(e);
  }
}
