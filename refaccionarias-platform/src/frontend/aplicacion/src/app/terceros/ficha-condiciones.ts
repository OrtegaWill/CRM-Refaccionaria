import {
  ChangeDetectionStrategy,
  Component,
  effect,
  inject,
  input,
  signal,
  untracked,
} from '@angular/core';
import { IntentoLogico } from '@nucleo';
import { AdministracionServicio } from '@nucleo/administracion';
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

/**
 * Condiciones comerciales del tercero (IT-024; SPEC-TER-001 §5.1 y §9): el bloque de cliente (lista de
 * precios, descuento, vigencia, tope en porcentaje y vendedor) y el de proveedor (condiciones de pago, plazo de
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
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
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
  protected readonly listas = signal<OpcionSelector[]>([]);
  protected readonly vendedores = signal<OpcionSelector[]>([]);
  protected readonly monedas = signal<OpcionSelector[]>([]);

  protected readonly listaPrecioId = signal<string | null>(null);
  protected readonly descuento = signal('');
  protected readonly tope = signal('');
  protected readonly desde = signal('');
  protected readonly hasta = signal('');
  protected readonly vendedorId = signal<string | null>(null);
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
    const r = await this.api.obtenerCondiciones(this.terceroId());
    if (!r.ok) {
      this.error.set(r.error);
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
    const cl = c.cliente;
    this.listaPrecioId.set(cl?.listaPrecioId ?? null);
    this.descuento.set(cl?.descuentoPorcentaje == null ? '' : String(cl.descuentoPorcentaje));
    this.tope.set(cl?.descuentoTope == null ? '' : String(cl.descuentoTope));
    this.desde.set(soloFecha(cl?.descuentoDesde ?? null));
    this.hasta.set(soloFecha(cl?.descuentoHasta ?? null));
    this.vendedorId.set(cl?.vendedorId ?? null);
    const pr = c.proveedor;
    this.condicionesPago.set(pr?.condicionesPago ?? '');
    this.plazo.set(pr?.plazoEntregaDias == null ? '' : String(pr.plazoEntregaDias));
    this.monedaId.set(pr?.monedaId ?? null);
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
      if (this.desde().trim() !== '' && !d) e['desde'] = 'Usa AAAA-MM-DD.';
      if (this.hasta().trim() !== '' && !h) e['hasta'] = 'Usa AAAA-MM-DD.';
      if (d && h && h < d) e['hasta'] = 'La fecha final no puede ser anterior a la inicial.';
      if ((d || h) && pct === null && !e['descuento'])
        e['descuento'] = 'Una vigencia necesita un porcentaje.';
      cliente = {
        listaPrecioId: this.listaPrecioId(),
        descuentoPorcentaje: pct,
        descuentoDesde: d,
        descuentoHasta: h,
        descuentoTope: tope,
        vendedorId: this.vendedorId(),
        version: c.cliente.version,
      };
    }
    if (c.proveedor) {
      const dias = this.plazo().trim() === '' ? null : aEntero(this.plazo());
      if (this.plazo().trim() !== '' && dias === null) e['plazo'] = 'Escribe un número de días.';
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
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.aplicar(r.valor);
    this.notificaciones.mostrar('Condiciones guardadas');
  }
}
