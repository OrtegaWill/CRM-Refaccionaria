import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { SesionServicio, tienePermiso } from '@nucleo';
import { InventariosServicio } from '@nucleo/inventarios';
import type {
  ErrorDeApi,
  ExistenciaRed as Consulta,
  SucursalConExistencia,
} from '@nucleo/inventarios';
import { Aviso, Boton, EstadoVacio, Insignia } from '@ui';
import { SelectorConcepto } from '../catalogo/selector-concepto';
import { mostrarFecha } from '../ter-cat/comun';
import { cantidad } from './comun-inv';
import { PERMISOS_INV } from './permisos';

/** Quien puede ver la cantidad exacta de otras sucursales (SPEC-INV-003 §9, DN-I-07). */
const PERMISO_CANTIDAD = PERMISOS_INV.consultarRedCantidad;

/**
 * Existencia en red (SPEC-INV-003 §5.3, AC-INV-14, FR-INV-016; IT-465): qué sucursales de la empresa tienen un
 * producto, con la fecha del dato de cada una. Es **informativa**: no aparta ni promete nada, y «no hay en otra
 * sucursal» **no es definitivo** (el dato puede estar atrasado o no haber llegado). La cantidad exacta solo se muestra
 * con `inv.existencia.consultar_red_cantidad` y solo si el servidor la mandó. Nunca hay costos. Pide
 * `inv.existencia.consultar`; elegir producto, `cat.producto.consultar`.
 */
@Component({
  selector: 'app-existencia-red',
  imports: [Aviso, Boton, EstadoVacio, Insignia, SelectorConcepto],
  template: `
    <section class="pagina" aria-labelledby="titulo-existencia-red">
      <header class="encabezado">
        <h2 id="titulo-existencia-red">Existencia en otras sucursales</h2>
      </header>
      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para consultar las existencias">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        @if (!puedeBuscar()) {
          <ui-aviso tono="advertencia" data-sin-catalogo>
            Para elegir un producto necesitas el permiso de consultar el catálogo.
          </ui-aviso>
        } @else {
          <form class="formulario" novalidate (submit)="consultar($event)">
            <app-selector-concepto
              etiqueta="Producto"
              [error]="errorConcepto()"
              [(valor)]="concepto"
            />
            <div class="acciones">
              <button
                uiBoton
                type="submit"
                variante="primario"
                data-consultar
                [disabled]="cargando()"
              >
                Consultar
              </button>
            </div>
          </form>
        }
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            <button uiBoton type="button" data-reintentar (click)="consultar()">Reintentar</button>
          </ui-aviso>
        }
        @if (cargando()) {
          <p class="texto" role="status">Consultando las demás sucursales…</p>
        }
        @if (resultado(); as r) {
          <h3 data-producto>{{ r.codigo }} · {{ r.nombre }}</h3>
          <ui-aviso [tono]="r.disponibleEnRed ? 'informacion' : 'advertencia'" data-resumen>
            @if (r.disponibleEnRed) {
              Hay existencia reportada en otra sucursal. Es informativa: no se aparta ni se promete.
            } @else {
              Ninguna sucursal reporta existencia con los últimos datos recibidos. Esto no es
              definitivo: el dato puede estar atrasado. Confirma con la sucursal o cotiza.
            }
          </ui-aviso>
          @if (r.sucursales.length === 0) {
            <p class="texto" data-sin-sucursales>
              No hay otras sucursales con datos de este producto.
            </p>
          } @else {
            <div class="marco-tabla">
              <table class="tabla-simple" aria-label="Existencia por sucursal" data-sucursales>
                <thead>
                  <tr>
                    <th scope="col">Sucursal</th>
                    <th scope="col">Existencia</th>
                    @if (verCantidad()) {
                      <th scope="col" class="cifra">Cantidad</th>
                    }
                    <th scope="col">Dato al</th>
                    <th scope="col">Estado del dato</th>
                  </tr>
                </thead>
                <tbody>
                  @for (s of r.sucursales; track s.sucursalId) {
                    <tr data-sucursal>
                      <td>{{ s.nombre }}</td>
                      <td>{{ s.hayExistencia ? 'Hay' : 'No reporta existencia' }}</td>
                      @if (verCantidad()) {
                        <td class="cifra">{{ cantidadDe(s) }}</td>
                      }
                      <td>{{ fecha(s.fechaCorte) }} · {{ antiguedad(s.antiguedadMin) }}</td>
                      <td>
                        <ui-insignia
                          [tono]="s.estadoDato === 'atrasado' ? 'advertencia' : 'correcto'"
                          [texto]="s.estadoDato === 'atrasado' ? 'Atrasado' : 'Vigente'"
                        />
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          }
        }
      }
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ExistenciaRed {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly router = inject(Router);
  /** Cuenta de consultas: solo la última responde a la pantalla (una lenta no pisa a una nueva). */
  private vuelta = 0;

  protected readonly concepto = signal<string | null>(null);
  protected readonly errorConcepto = signal<string | null>(null);
  protected readonly resultado = signal<Consulta | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly cargando = signal(false);

  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.consultar),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly puedeBuscar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.consultarConceptos),
  );
  protected readonly verCantidad = computed(
    () =>
      tienePermiso(this.sesion.permisos(), PERMISO_CANTIDAD) &&
      (this.resultado()?.sucursales.some((s) => s.disponible !== undefined) ?? false),
  );
  protected fecha = mostrarFecha;

  protected cantidadDe(s: SucursalConExistencia): string {
    return s.disponible === undefined ? '' : cantidad(s.disponible);
  }

  protected antiguedad(minutos: number): string {
    if (minutos < 1) return 'hace menos de un minuto';
    if (minutos < 60) return `hace ${minutos} min`;
    const h = Math.floor(minutos / 60);
    return h < 24 ? `hace ${h} h` : `hace ${Math.floor(h / 24)} d`;
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }

  protected async consultar(evento?: Event): Promise<void> {
    evento?.preventDefault();
    const id = this.concepto();
    this.errorConcepto.set(id ? null : 'Elige el producto.');
    if (!id) return;
    const mia = ++this.vuelta;
    this.error.set(null);
    this.cargando.set(true);
    const r = await this.api.consultarExistenciaRed(id);
    if (mia !== this.vuelta) return;
    this.cargando.set(false);
    if (r.ok) this.resultado.set(r.valor);
    else {
      this.resultado.set(null);
      this.error.set(r.error);
    }
  }
}
