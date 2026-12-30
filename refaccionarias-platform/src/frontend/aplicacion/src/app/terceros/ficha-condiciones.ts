import {
  ChangeDetectionStrategy,
  Component,
  Signal,
  WritableSignal,
  effect,
  inject,
  input,
  signal,
  untracked,
} from '@angular/core';
import { IntentoLogico } from '@nucleo';
import { AdministracionServicio, CODIGO_VERSION_OBSOLETA } from '@nucleo/administracion';
import { CatalogoServicio } from '@nucleo/catalogo';
import { ControlServicio } from '@nucleo/control';
import type {
  CambioDeCondiciones,
  CondicionDeCliente,
  CondicionDeProveedor,
  Condiciones,
  ErrorDeApi,
} from '@nucleo/terceros';
import { TercerosServicio } from '@nucleo/terceros';
import { Aviso, Boton, Campo, NotificacionServicio, SuperposicionServicio } from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';
import { aDecimal, aEntero, aFechaIso, mostrarFecha, o_null } from '../ter-cat/comun';
import { pedirMotivo } from '../ter-cat/motivo';

/** Fecha de una condición escrita como AAAA-MM-DD (hora local). */
const soloFecha = (iso: string | null): string => (iso ? mostrarFecha(iso).slice(0, 10) : '');

/** «Hasta D» incluye todo el día D del equipo (DEC-218). Una hora escrita a propósito se respeta. */
function finDeVigencia(texto: string): string | null {
  const iso = aFechaIso(texto);
  if (!iso || texto.trim().length > 10) return iso;
  const f = new Date(iso);
  f.setHours(23, 59, 59, 999);
  return f.toISOString();
}

const CONFLICTO: ErrorDeApi = {
  clase: 'version',
  codigo: CODIGO_VERSION_OBSOLETA,
  mensaje:
    'Otra persona cambió estas condiciones mientras usted las editaba. Ya se volvieron a leer y lo que usted escribió se conserva: revíselo y guarde de nuevo.',
  recargar: false,
};

const texto = (n: number | null | undefined): string => (n == null ? '' : String(n));

function campo<T extends string | null>(
  rotulo: string,
  destino: WritableSignal<T>,
  leer: (c: Condiciones) => T,
  opciones?: Signal<readonly OpcionSelector[]>,
) {
  return {
    rotulo,
    leer: (c: Condiciones): string | null => leer(c),
    actual: (): string | null => destino(),
    poner: (v: string | null) => destino.set(v as T),
    mostrar: (v: string | null): string =>
      v === null || v === ''
        ? 'sin definir'
        : (opciones?.().find((o) => o.valor === v)?.etiqueta ?? v),
  };
}

/**
 * Condiciones comerciales del tercero (IT-024; SPEC-TER-001 §5.1 y §9): el bloque de cliente (lista de
 * precios, descuento, vigencia, tope en porcentaje, vendedor y si exige la unidad en cada venta, SPEC-VEN-004) y el de proveedor (condiciones de pago, plazo de
 * entrega y moneda). Cada bloque solo aparece si el tercero tiene ese rol. Guardar pide el motivo (queda en
 * bitácora). Que gane el mayor de los descuentos de una línea lo decide VEN, no esta pantalla (regla dura 7).
 * Solo se ve con `ter.tercero.condiciones`.
 */
@Component({
  selector: 'app-ficha-condiciones',
  imports: [Aviso, Boton, Campo, Selector],
  template: `
    <section class="seccion" aria-labelledby="titulo-condiciones">
      <h3 id="titulo-condiciones">Condiciones comerciales</h3>
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          @if (sinLectura()) {
            <button uiBoton type="button" data-reintentar (click)="reintentar()">Reintentar</button>
          }
        </ui-aviso>
      }
      @if (cambiadas().length) {
        <ui-aviso
          tono="advertencia"
          titulo="Otra persona cambió lo que usted escribió"
          data-cambiadas
        >
          Se conserva lo suyo; al guardar reemplaza lo de la otra persona.
          @for (t of cambiadas(); track t) {
            <span class="ayuda" data-cambiada>{{ t }}</span>
          }
        </ui-aviso>
      }
      @if (condiciones(); as c) {
        <form class="formulario" novalidate (submit)="guardar($event)">
          @if (c.cliente) {
            <fieldset class="seccion" data-bloque-cliente>
              <legend class="titulo-seccion">Como cliente</legend>
              <ui-selector
                etiqueta="Lista de precios"
                marcador="Sin lista"
                [opciones]="listas()"
                [buscable]="true"
                [(valor)]="listaPrecioId"
              />
              <div class="rejilla">
                <ui-campo
                  etiqueta="Descuento (%)"
                  [(valor)]="descuento"
                  [error]="errores()['descuento'] ?? null"
                />
                <ui-campo
                  etiqueta="Tope de descuento (%)"
                  [(valor)]="tope"
                  [error]="errores()['tope'] ?? null"
                />
                <ui-campo
                  etiqueta="Descuento desde (AAAA-MM-DD)"
                  [(valor)]="desde"
                  [error]="errores()['desde'] ?? null"
                />
                <ui-campo
                  etiqueta="Descuento hasta (AAAA-MM-DD)"
                  [(valor)]="hasta"
                  [error]="errores()['hasta'] ?? null"
                />
              </div>
              <ui-selector
                etiqueta="Vendedor"
                marcador="Sin vendedor"
                [opciones]="vendedores()"
                [buscable]="true"
                [(valor)]="vendedorId"
              />
              <label class="casilla-fila">
                <input
                  class="casilla"
                  type="checkbox"
                  data-exige-unidad
                  [checked]="exigeUnidad() === 'si'"
                  (change)="exigeUnidad.set($any($event.target).checked ? 'si' : null)"
                />
                Exige unidad en cada venta
              </label>
              <p class="ayuda">
                En una línea de venta gana el mayor descuento; los descuentos no se suman.
              </p>
            </fieldset>
          }
          @if (c.proveedor) {
            <fieldset class="seccion" data-bloque-proveedor>
              <legend class="titulo-seccion">Como proveedor</legend>
              <ui-campo etiqueta="Condiciones de pago" [(valor)]="condicionesPago" />
              <ui-campo
                etiqueta="Plazo de entrega (días)"
                [(valor)]="plazo"
                [error]="errores()['plazo'] ?? null"
              />
              <ui-selector
                etiqueta="Moneda"
                marcador="Sin moneda"
                [opciones]="monedas()"
                [(valor)]="monedaId"
              />
            </fieldset>
          }
          @if (!c.cliente && !c.proveedor) {
            <p class="texto" data-sin-roles>
              Este tercero no es cliente ni proveedor: no tiene condiciones comerciales.
            </p>
          }
          @if (puedeEditar() && (c.cliente || c.proveedor)) {
            <div class="acciones">
              <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
                Guardar condiciones
              </button>
            </div>
          }
        </form>
      }
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FichaCondiciones {
  readonly terceroId = input.required<string>();
  readonly puedeEditar = input(false);

  private readonly api = inject(TercerosServicio);
  private readonly catalogo = inject(CatalogoServicio);
  private readonly admin = inject(AdministracionServicio);
  private readonly control = inject(ControlServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly intento = new IntentoLogico();

  protected readonly condiciones = signal<Condiciones | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly errores = signal<Record<string, string>>({});
  /** La última lectura falló: la primera (`carga`) o la que sigue a un 409 (`relectura`). */
  protected readonly sinLectura = signal<'carga' | 'relectura' | null>(null);
  /** Lo que la persona escribió y otra cambió mientras tanto, con el valor que quedó guardado. */
  protected readonly cambiadas = signal<readonly string[]>([]);
  protected readonly listas = signal<OpcionSelector[]>([]);
  protected readonly vendedores = signal<OpcionSelector[]>([]);
  protected readonly monedas = signal<OpcionSelector[]>([]);

  protected readonly listaPrecioId = signal<string | null>(null);
  protected readonly descuento = signal('');
  protected readonly tope = signal('');
  protected readonly desde = signal('');
  protected readonly hasta = signal('');
  protected readonly vendedorId = signal<string | null>(null);
  /** `'si'` con la marca puesta (texto para que el 409 la trate como los demás campos). */
  protected readonly exigeUnidad = signal<'si' | null>(null);
  protected readonly condicionesPago = signal('');
  protected readonly plazo = signal('');
  protected readonly monedaId = signal<string | null>(null);

  constructor() {
    effect(() => {
      this.terceroId();
      untracked(() => void this.cargar());
    });
  }

  private async cargar(): Promise<void> {
    this.error.set(null);
    this.sinLectura.set(null);
    this.cambiadas.set([]);
    this.condiciones.set(null);
    const id = this.terceroId();
    const r = await this.api.obtenerCondiciones(id);
    if (id !== this.terceroId()) return;
    if (!r.ok) {
      this.error.set(r.error);
      this.sinLectura.set('carga');
      return;
    }
    this.aplicar(r.valor);
    // Los selectores se llenan con lo que la sesión pueda leer; si no puede, queda el valor actual.
    const [l, u, m] = await Promise.all([
      this.catalogo.listarListas({ pagina: 1, tamano: 200, activa: true }),
      this.admin.listarUsuarios({ pagina: 1, tamano: 200, estado: 'activo' }),
      this.control.listarCatalogo('monedas', { pagina: 1, tamano: 200, activo: true }),
    ]);
    if (l.ok) this.listas.set(l.valor.datos.map((x) => ({ valor: x.id, etiqueta: x.nombre })));
    if (u.ok) this.vendedores.set(u.valor.datos.map((x) => ({ valor: x.id, etiqueta: x.nombre })));
    if (m.ok)
      this.monedas.set(
        m.valor.datos.map((x) => ({ valor: x.id, etiqueta: x.descripcion || x.clave })),
      );
  }

  private aplicar(c: Condiciones): void {
    this.condiciones.set(c);
    for (const campo of this.campos) campo.poner(campo.leer(c));
  }

  /** Cada campo de la captura: su rótulo, cómo sale de lo guardado y dónde se escribe. */
  private readonly campos = [
    campo(
      'Lista de precios',
      this.listaPrecioId,
      (c) => c.cliente?.listaPrecioId ?? null,
      this.listas,
    ),
    campo('Descuento (%)', this.descuento, (c) => texto(c.cliente?.descuentoPorcentaje)),
    campo('Tope de descuento (%)', this.tope, (c) => texto(c.cliente?.descuentoTope)),
    campo('Descuento desde', this.desde, (c) => soloFecha(c.cliente?.descuentoDesde ?? null)),
    campo('Descuento hasta', this.hasta, (c) => soloFecha(c.cliente?.descuentoHasta ?? null)),
    campo('Vendedor', this.vendedorId, (c) => c.cliente?.vendedorId ?? null, this.vendedores),
    {
      rotulo: 'Exige unidad en cada venta',
      leer: (c: Condiciones): string | null => (c.cliente?.exigeUnidad ? 'si' : null),
      actual: (): string | null => this.exigeUnidad(),
      poner: (v: string | null) => this.exigeUnidad.set(v === 'si' ? 'si' : null),
      mostrar: (v: string | null): string => (v === 'si' ? 'sí' : 'no'),
    },
    campo('Condiciones de pago', this.condicionesPago, (c) => c.proveedor?.condicionesPago ?? ''),
    campo('Plazo de entrega (días)', this.plazo, (c) => texto(c.proveedor?.plazoEntregaDias)),
    campo('Moneda', this.monedaId, (c) => c.proveedor?.monedaId ?? null, this.monedas),
  ];

  /**
   * Tras un 409: se toma la versión vigente sin perder lo escrito. Lo que la persona no tocó pasa a lo nuevo; lo que
   * tocó se conserva y, si la otra persona también lo cambió, se le dice. Nada se reenvía solo.
   */
  private async releer(): Promise<boolean> {
    const antes = this.condiciones();
    if (!antes) return false;
    const id = this.terceroId();
    const r = await this.api.obtenerCondiciones(id);
    if (id !== this.terceroId()) return false;
    if (!r.ok) {
      this.error.set(r.error);
      this.sinLectura.set('relectura');
      return false;
    }
    const cambiadas: string[] = [];
    for (const campo of this.campos) {
      const viejo = campo.leer(antes);
      const nuevo = campo.leer(r.valor);
      const escrito = campo.actual();
      if (escrito === viejo) campo.poner(nuevo);
      else if (nuevo !== viejo && nuevo !== escrito)
        cambiadas.push(`${campo.rotulo}: ahora ${campo.mostrar(nuevo)}.`);
    }
    this.condiciones.set(r.valor);
    this.cambiadas.set(cambiadas);
    this.sinLectura.set(null);
    return true;
  }

  protected async reintentar(): Promise<void> {
    if (this.sinLectura() === 'carga') return this.cargar();
    if (this.ocupado()) return;
    this.ocupado.set(true);
    if (await this.releer()) this.error.set(CONFLICTO);
    this.ocupado.set(false);
  }

  /** Valida y arma el cuerpo; `null` si algo no es válido (los errores quedan en pantalla). */
  private armar(c: Condiciones): CambioDeCondiciones | null {
    const e: Record<string, string> = {};
    let cliente: CondicionDeCliente | undefined;
    let proveedor: CondicionDeProveedor | undefined;
    if (c.cliente) {
      const pct = this.descuento().trim() === '' ? null : aDecimal(this.descuento());
      if (this.descuento().trim() !== '' && (pct === null || pct > 100))
        e['descuento'] = 'El porcentaje debe estar entre 0 y 100.';
      const tope = this.tope().trim() === '' ? null : aDecimal(this.tope());
      if (this.tope().trim() !== '' && (tope === null || tope <= 0))
        e['tope'] = 'El tope debe ser un porcentaje positivo.';
      const d = this.desde().trim() === '' ? null : aFechaIso(this.desde());
      const h = this.hasta().trim() === '' ? null : finDeVigencia(this.hasta());
      if (this.desde().trim() !== '' && !d) e['desde'] = 'Use AAAA-MM-DD.';
      if (this.hasta().trim() !== '' && !h) e['hasta'] = 'Use AAAA-MM-DD.';
      if (d && h && h < d) e['hasta'] = 'La fecha final no puede ser anterior a la inicial.';
      if ((d || h) && pct === null && !e['descuento'])
        e['descuento'] = 'Una vigencia necesita un porcentaje.';
      // La marca solo viaja si la persona la cambió: omitida, el servidor la conserva (IT-598 D2).
      const exige = this.exigeUnidad() === 'si';
      cliente = {
        listaPrecioId: this.listaPrecioId(),
        descuentoPorcentaje: pct,
        descuentoDesde: d,
        descuentoHasta: h,
        descuentoTope: tope,
        vendedorId: this.vendedorId(),
        ...(exige !== (c.cliente.exigeUnidad === true) ? { exigeUnidad: exige } : {}),
        version: c.cliente.version,
      };
    }
    if (c.proveedor) {
      const dias = this.plazo().trim() === '' ? null : aEntero(this.plazo());
      if (this.plazo().trim() !== '' && dias === null) e['plazo'] = 'Escriba un número de días.';
      proveedor = {
        condicionesPago: o_null(this.condicionesPago()),
        plazoEntregaDias: dias,
        monedaId: this.monedaId(),
        version: c.proveedor.version,
      };
    }
    this.errores.set(e);
    return Object.keys(e).length
      ? null
      : { ...(cliente ? { cliente } : {}), ...(proveedor ? { proveedor } : {}) };
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    const c = this.condiciones();
    if (!c || this.ocupado()) return;
    this.error.set(null);
    const cambio = this.armar(c);
    if (!cambio) return;
    const motivo = await pedirMotivo(this.superposicion, {
      titulo: 'Cambiar condiciones',
      mensaje:
        'Las condiciones comerciales son sensibles: el cambio queda en bitácora con su motivo.',
      textoConfirmar: 'Guardar condiciones',
      obligatorio: true,
    });
    if (motivo === null) return;
    const cuerpo = { ...cambio, motivo };
    this.ocupado.set(true);
    const r = await this.intento.ejecutar(cuerpo, (k) =>
      this.api.editarCondiciones(this.terceroId(), cuerpo, k),
    );
    if (!r.ok) {
      if (r.error.codigo !== CODIGO_VERSION_OBSOLETA) this.error.set(r.error);
      else if (await this.releer()) this.error.set(CONFLICTO);
      this.ocupado.set(false);
      return;
    }
    this.ocupado.set(false);
    this.sinLectura.set(null);
    this.cambiadas.set([]);
    this.aplicar(r.valor);
    this.notificaciones.mostrar('Condiciones guardadas');
  }
}
