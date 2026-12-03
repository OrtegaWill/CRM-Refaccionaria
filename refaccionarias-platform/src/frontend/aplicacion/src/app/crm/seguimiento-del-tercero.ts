import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  output,
  signal,
  untracked,
} from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { CrmServicio, type ErrorDeApi, type Interaccion } from '@nucleo/crm';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { tienePermiso } from '@nucleo/sesion/permisos';
import { Aviso, Boton, EstadoVacio, SuperposicionServicio } from '@ui';
import { mostrarFecha } from '../ter-cat/comun';
import { ETIQUETA_TIPO } from './etiquetas';
import { PanelDeRegistro, type DatosDelPanelDeRegistro } from './panel-registro';
import { PERMISOS_CRM, puedeLeerCrm } from './permisos';

export const TAMANO_DE_LA_LINEA = 20;

/**
 * Pestaña «Seguimiento» de la ficha del tercero (SPEC-CRM-001 §6.1, punto 10), como componente independiente.
 * Entradas: `terceroId` y `terceroNombre`. Salida: `registrado` cuando se guardó algo (la ficha puede refrescar su
 * historial). La pestaña no existe sin `crm.actividad.registrar` o `consultar_todas`: quien la monte debe usar
 * `puedeLeerCrm`; aquí, además, sin ninguno de los dos no se pinta nada. Con solo consulta no hay «Registrar».
 */
@Component({
  selector: 'app-seguimiento-del-tercero',
  imports: [Aviso, Boton, EstadoVacio],
  template: `
    @if (puedeVer()) {
      <section class="seccion" aria-labelledby="titulo-seguimiento">
        <header class="encabezado">
          <h3 id="titulo-seguimiento">Seguimiento</h3>
          @if (puedeEscribir()) {
            <button uiBoton type="button" variante="primario" data-registrar (click)="registrar()">
              Registrar
            </button>
          }
        </header>
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            <button uiBoton type="button" data-reintentar (click)="cargar(true)">Reintentar</button>
          </ui-aviso>
        } @else if (cargando() && datos().length === 0) {
          <p class="texto" role="status" data-cargando>Cargando seguimiento…</p>
        } @else if (datos().length === 0) {
          @if (puedeEscribir()) {
            <ui-estado-vacio
              variante="sin-datos"
              titulo="Todavía no hay seguimiento con este cliente."
            >
              <button uiBoton accion type="button" (click)="registrar()">Registrar</button>
            </ui-estado-vacio>
          } @else {
            <p class="texto" data-vacio>Todavía no hay seguimiento con este cliente.</p>
          }
        } @else {
          <ol class="linea" aria-label="Interacciones, de la más reciente a la más antigua">
            @for (i of datos(); track i.id) {
              <li data-interaccion>
                <span class="meta">
                  <strong>{{ tipos[i.tipo] }}</strong>
                  <span>{{ mostrarFecha(i.momento) }}</span>
                  <span>{{ i.autor.nombre }}</span>
                  @if (i.contacto; as c) {
                    <span>Con {{ c.nombre }}</span>
                  }
                  @if (i.relacionado; as r) {
                    <span>Documento {{ r.folio }}</span>
                  }
                </span>
                <p class="texto-libre">{{ i.resumen }}</p>
              </li>
            }
          </ol>
          @if (hayMas()) {
            <button uiBoton type="button" data-ver-mas [disabled]="cargando()" (click)="verMas()">
              Ver más
            </button>
          }
        }
      </section>
    }
  `,
  styleUrls: ['../administracion/compartido/estilos.css', './estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SeguimientoDelTercero {
  readonly terceroId = input.required<string>();
  readonly terceroNombre = input.required<string>();
  readonly registrado = output<void>();

  private readonly api = inject(CrmServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);

  protected readonly tipos = ETIQUETA_TIPO;
  protected readonly mostrarFecha = mostrarFecha;
  protected readonly puedeVer = computed(
    () => this.sesion.permisosListos() && puedeLeerCrm(this.sesion.permisos()),
  );
  protected readonly puedeEscribir = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_CRM.registrar),
  );

  protected readonly datos = signal<readonly Interaccion[]>([]);
  protected readonly total = signal(0);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly hayMas = computed(() => this.datos().length < this.total());
  private pagina = 1;
  private consulta = 0;

  constructor() {
    effect(() => {
      this.terceroId();
      if (this.puedeVer()) untracked(() => void this.cargar(true));
    });
  }

  /** `desdeElPrincipio`: vuelve a la página 1 (recarga). Si no, agrega la siguiente. */
  protected async cargar(desdeElPrincipio: boolean): Promise<void> {
    const mia = ++this.consulta;
    const pagina = desdeElPrincipio ? 1 : this.pagina + 1;
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.listarInteracciones({
      terceroId: this.terceroId(),
      pagina,
      tamano: TAMANO_DE_LA_LINEA,
    });
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (r.ok) {
      this.pagina = pagina;
      this.total.set(r.valor.total);
      this.datos.update((viejos) =>
        desdeElPrincipio ? r.valor.datos : [...viejos, ...r.valor.datos],
      );
    } else {
      // Lo que ya se veía se conserva; el error se avisa aparte y nunca se pinta como lista vacía.
      this.error.set(r.error);
    }
  }

  protected verMas(): void {
    void this.cargar(false);
  }

  protected async registrar(): Promise<void> {
    if (!this.puedeEscribir()) return;
    const ref = this.superposicion.abrirPanel<unknown, DatosDelPanelDeRegistro>(PanelDeRegistro, {
      titulo: 'Registrar seguimiento',
      datos: { tercero: { id: this.terceroId(), nombre: this.terceroNombre() } },
    });
    if (await firstValueFrom(ref.cerrado)) {
      this.registrado.emit();
      void this.cargar(true);
    }
  }
}
