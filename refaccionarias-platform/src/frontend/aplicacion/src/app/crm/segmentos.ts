import {
  ChangeDetectionStrategy,
  Component,
  TemplateRef,
  computed,
  effect,
  inject,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { Router } from '@angular/router';
import { CrmServicio, type ErrorDeApi, type Segmento } from '@nucleo/crm';
import { tienePermiso } from '@nucleo/sesion/permisos';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { Aviso, Boton, EstadoVacio, SuperposicionServicio } from '@ui';
import {
  AjusteFilas,
  ColumnaTabla,
  FilasServicio,
  InterruptorFilas,
  Tabla,
  recargarAlCambiarTamano,
} from '@ui/pesados';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { fechaCorta } from './etiquetas';
import { PERMISOS_CRM } from './permisos';
import { resumenDeCriterios } from './segmento-etiquetas';
import { SegmentoFicha, type DatosDeSegmentoFicha } from './segmento-ficha';
import { SegmentoTerceros, type DatosDeSegmentoTerceros } from './segmento-terceros';

/**
 * Segmentos de la sucursal (SPEC-CRM-002 §6 punto 6; US-CRM-012). La lista muestra cada segmento con el resumen de sus
 * criterios; «Nuevo segmento» y abrir uno requieren `crm.oportunidad.administrar` (el servidor también lo exige). «Ver
 * terceros» abre el recorrido paginado. Un error nunca se pinta como lista vacía.
 */
@Component({
  selector: 'app-crm-segmentos',
  imports: [AjusteFilas, Aviso, Boton, EstadoVacio, InterruptorFilas, PiePaginacion, Tabla],
  template: `
    <section class="pagina" aria-labelledby="titulo-segmentos">
      <header class="encabezado">
        <h2 id="titulo-segmentos">Segmentos</h2>
        @if (puedeEscribir()) {
          <button uiBoton type="button" variante="primario" data-nuevo (click)="nuevo()">
            Nuevo segmento
          </button>
        }
      </header>

      @if (!puedeVer()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para ver los segmentos">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          <button uiBoton type="button" data-reintentar (click)="cargar()">Reintentar</button>
        </ui-aviso>
      } @else {
        <div class="fila-controles"><ui-interruptor-filas /></div>
        <!-- Diseño 2026-12: la tabla llena el alto libre, se desplaza sola y su encabezado queda fijo. -->
        <div class="contenedor-tabla ajustada" uiAjusteFilas>
          <ui-tabla
            [ajustar]="filas.ajustar()"
            [desplazar]="!filas.ajustar()"
            etiqueta="Segmentos"
            [columnas]="columnas()"
            [filas]="datos()"
            [claveFila]="claveFila"
            [cargando]="cargando()"
            [conservarFilas]="conservarFilas()"
            tituloVacio="Aún no hay segmentos."
            varianteVacio="sin-datos"
            accionVacio=""
            (activar)="abrir($event)"
          />
        </div>
        <app-pie-paginacion
          [pagina]="pagina()"
          [total]="total()"
          [tamano]="filas.tamano()"
          [cargando]="cargando()"
          elementos="segmentos"
          (ir)="irA($event)"
        />
      }

      <ng-template #celdaTerceros let-s>
        <button
          uiBoton
          type="button"
          variante="fantasma"
          tamano="compacto"
          data-terceros
          [attr.aria-label]="'Ver terceros de ' + s.nombre"
          (click)="$event.stopPropagation(); verTerceros(s)"
        >
          Ver terceros
        </button>
      </ng-template>
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', './estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Segmentos {
  private readonly api = inject(CrmServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly router = inject(Router);

  protected readonly puedeVer = computed(
    () =>
      this.sesion.permisosListos() &&
      tienePermiso(this.sesion.permisos(), PERMISOS_CRM.administrarOportunidades),
  );
  protected readonly puedeEscribir = this.puedeVer;

  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  protected readonly filas = inject(FilasServicio);
  protected readonly datos = signal<readonly Segmento[]>([]);
  /** Consulta (página y tamaño) de las filas que hay en `datos` (IT-810). */
  private readonly consultaMostrada = signal<string | null>(null);
  /** Releer la misma página conserva las filas y el foco (IT-810); cambiar página o tamaño las quita. */
  protected readonly conservarFilas = computed(
    () =>
      this.consultaMostrada() !== null &&
      this.consultaMostrada() === `${this.pagina()}|${this.filas.tamano()}`,
  );
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  private consulta = 0;

  private readonly celdaTerceros = viewChild<TemplateRef<{ $implicit: Segmento }>>('celdaTerceros');
  protected readonly columnas = computed<ColumnaTabla<Segmento>[]>(() => [
    { clave: 'nombre', encabezado: 'Nombre', peso: 3, valor: (s) => s.nombre },
    {
      clave: 'criterios',
      encabezado: 'Criterios',
      peso: 4,
      valor: (s) => resumenDeCriterios(s.criterios),
    },
    {
      clave: 'creado',
      encabezado: 'Creado',
      tipo: 'codigo',
      valor: (s) => fechaCorta(s.creadoEn),
    },
    { clave: 'terceros', encabezado: 'Terceros', plantilla: this.celdaTerceros() },
  ]);
  protected readonly claveFila = (s: Segmento) => s.id;

  constructor() {
    recargarAlCambiarTamano(() => {
      if (!this.puedeVer()) return;
      this.pagina.set(1);
      void this.cargar();
    });
    effect(() => {
      if (this.puedeVer()) untracked(() => void this.cargar());
    });
  }

  protected async cargar(): Promise<void> {
    const clave = `${this.pagina()}|${this.filas.tamano()}`;
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.listarSegmentos({
      pagina: this.pagina(),
      tamano: this.filas.tamano(),
    });
    // Una respuesta vieja que llega tarde no pisa a la última consulta.
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (r.ok) {
      this.datos.set(r.valor.datos);
      this.total.set(r.valor.total);
      this.consultaMostrada.set(clave);
    } else {
      this.datos.set([]);
      this.consultaMostrada.set(null);
      this.error.set(r.error);
    }
  }

  protected irA(pagina: number): void {
    if (pagina < 1 || pagina === this.pagina()) return;
    this.pagina.set(pagina);
    void this.cargar();
  }

  /** La lista se relee al cerrar el panel: el servidor dice lo que quedó guardado. */
  protected nuevo(): void {
    this.superposicion.abrirPanel<Segmento, DatosDeSegmentoFicha>(SegmentoFicha, {
      titulo: 'Nuevo segmento',
      datos: {},
      releer: () => void this.cargar(),
    });
  }

  protected abrir(segmento: Segmento): void {
    this.superposicion.abrirPanel<Segmento, DatosDeSegmentoFicha>(SegmentoFicha, {
      titulo: 'Segmento',
      datos: { segmento },
      releer: () => void this.cargar(),
    });
  }

  protected verTerceros(segmento: Segmento): void {
    this.superposicion.abrirPanel<void, DatosDeSegmentoTerceros>(SegmentoTerceros, {
      titulo: 'Terceros del segmento',
      datos: { id: segmento.id, nombre: segmento.nombre },
    });
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
