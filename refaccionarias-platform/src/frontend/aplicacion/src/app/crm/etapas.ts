import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { CrmServicio, type ErrorDeApi, type Etapa } from '@nucleo/crm';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { tienePermiso } from '@nucleo/sesion/permisos';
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
import { EtapaFicha, TIPOS_DE_ETAPA, type DatosDeEtapaFicha } from './etapa-ficha';
import { PERMISOS_CRM } from './permisos';

/**
 * Etapas del embudo (SPEC-CRM-002 §4 y §9; US-CRM-013): todas las de la empresa, activas o no, con alta y corrección en panel.
 * Exige `crm.etapa.administrar`. Nada se siembra: los nombres y las probabilidades los captura el negocio. Un error nunca
 * se pinta como lista vacía.
 */
@Component({
  selector: 'app-crm-etapas',
  imports: [AjusteFilas, Aviso, Boton, EstadoVacio, InterruptorFilas, PiePaginacion, Tabla],
  template: `
    <section class="pagina" aria-labelledby="titulo-etapas">
      <header class="encabezado">
        <h2 id="titulo-etapas">Etapas del embudo</h2>
        @if (puedeEscribir()) {
          <button uiBoton type="button" variante="primario" data-nueva (click)="nueva()">
            Nueva etapa
          </button>
        }
      </header>

      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para administrar las etapas">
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
            etiqueta="Etapas"
            [columnas]="columnas"
            [filas]="datos()"
            [claveFila]="claveFila"
            [cargando]="cargando()"
            [conservarFilas]="conservarFilas()"
            tituloVacio="Aún no hay etapas."
            accionVacio=""
            (activar)="abrir($event)"
          />
        </div>
        <app-pie-paginacion
          [pagina]="pagina()"
          [total]="total()"
          [tamano]="filas.tamano()"
          [cargando]="cargando()"
          elementos="etapas"
          (ir)="irA($event)"
        />
      }
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', './estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Etapas {
  private readonly api = inject(CrmServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly sesion = inject(SesionServicio);

  protected readonly puedeEscribir = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_CRM.administrarEtapas),
  );
  protected readonly sinPermiso = computed(
    () => this.sesion.permisosListos() && !this.puedeEscribir(),
  );
  protected readonly filas = inject(FilasServicio);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  protected readonly datos = signal<readonly Etapa[]>([]);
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

  protected readonly columnas: ColumnaTabla<Etapa>[] = [
    { clave: 'nombre', encabezado: 'Etapa', peso: 3 },
    { clave: 'orden', encabezado: 'Orden', tipo: 'cifra' },
    { clave: 'probabilidadBase', encabezado: 'Probabilidad base (%)', tipo: 'cifra' },
    {
      clave: 'tipo',
      encabezado: 'Tipo',
      peso: 1,
      valor: (e) => TIPOS_DE_ETAPA.find((t) => t.valor === e.tipo)?.etiqueta ?? e.tipo,
    },
    {
      clave: 'activa',
      encabezado: 'Estado',
      peso: 1,
      valor: (e) => (e.activa ? 'Activa' : 'Desactivada'),
    },
  ];
  protected readonly claveFila = (e: Etapa) => e.id;
  private consulta = 0;

  constructor() {
    recargarAlCambiarTamano(() => {
      if (!this.puedeEscribir() || this.sesion.debeCambiarContrasena()) return;
      this.pagina.set(1);
      void this.cargar();
    });
    effect(() => {
      if (this.puedeEscribir() && !this.sesion.debeCambiarContrasena())
        untracked(() => void this.cargar());
    });
  }

  protected async cargar(): Promise<void> {
    const clave = `${this.pagina()}|${this.filas.tamano()}`;
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.listarTodasLasEtapas({
      pagina: this.pagina(),
      tamano: this.filas.tamano(),
    });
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

  protected async nueva(): Promise<void> {
    await this.abrirPanel('Nueva etapa', { etapa: null });
  }

  protected async abrir(e: Etapa): Promise<void> {
    if (this.puedeEscribir()) await this.abrirPanel('Etapa', { etapa: e });
  }

  private async abrirPanel(titulo: string, datos: DatosDeEtapaFicha): Promise<void> {
    const ref = this.superposicion.abrirPanel<Etapa | false, DatosDeEtapaFicha>(EtapaFicha, {
      titulo,
      datos,
      releer: () => void this.cargar(),
    });
    // Algo cambió: se vuelve a pedir lo que el servidor dice ahora.
    await firstValueFrom(ref.cerrado);
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
