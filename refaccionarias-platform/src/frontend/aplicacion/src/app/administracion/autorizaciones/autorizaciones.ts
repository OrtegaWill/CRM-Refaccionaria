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
import { firstValueFrom } from 'rxjs';
import { SesionServicio, formatearFechaHora } from '@nucleo';
import type { ErrorUi } from '@nucleo/administracion';
import { Autorizacion, AutorizacionesServicio, EstadoAutorizacion } from '@nucleo/control';
import { Aviso, Boton, EstadoVacio, SuperposicionServicio } from '@ui';
import {
  AjusteFilas,
  ColumnaTabla,
  FilasServicio,
  InterruptorFilas,
  Selector,
  Tabla,
  recargarAlCambiarTamano,
} from '@ui/pesados';
import { ETIQUETA_ESTADO_AUTORIZACION, textoDeValorConUnidad } from '../compartido/etiquetas';
import { resumenDeDetalles, textoDeSolicitud } from '../compartido/acciones';
import { puedeAutorizar } from '../compartido/permisos';
import { PiePaginacion } from '../compartido/pie-paginacion';
import { AutorizacionDetalle } from './autorizacion-detalle';

/**
 * Bandeja de autorizaciones (IT-020, alcance 2; SPEC-CORE-002 §5.1): las que la persona puede
 * resolver porque tiene el permiso de la acción con un límite suficiente (el servidor filtra), con el
 * detalle y los botones de aprobar y rechazar (con motivo).
 */
type FiltroDeEstado = EstadoAutorizacion | 'todos';

@Component({
  selector: 'app-autorizaciones',
  imports: [
    AjusteFilas,
    InterruptorFilas,
    Aviso,
    Boton,
    EstadoVacio,
    PiePaginacion,
    Selector,
    Tabla,
  ],
  template: `
    <section class="pagina" aria-labelledby="titulo-autorizaciones">
      <header class="encabezado">
        <h2 id="titulo-autorizaciones">Autorizaciones</h2>
        <button uiBoton type="button" (click)="cargar()">Actualizar</button>
      </header>

      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para resolver autorizaciones">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        <div class="herramientas">
          <ui-selector
            etiqueta="Estado"
            [opciones]="opcionesEstado"
            [valor]="estado()"
            (valorChange)="cambiarEstado($event)"
          />
          <ui-interruptor-filas />
        </div>

        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            <button uiBoton type="button" (click)="cargar()">Reintentar</button>
          </ui-aviso>
        }

        <div class="contenedor-tabla ajustada" uiAjusteFilas>
          <ui-tabla
            [ajustar]="filas.ajustar()"
            [desplazar]="!filas.ajustar()"
            etiqueta="Autorizaciones"
            [columnas]="columnas()"
            [filas]="datos()"
            [claveFila]="claveFila"
            [cargando]="cargando()"
            tituloVacio="No hay autorizaciones en este estado"
            descripcionVacio="Cuando alguien pida una excepción que puedas resolver, aparecerá aquí."
            varianteVacio="sin-datos"
            accionVacio="Actualizar"
            (accionVacioElegida)="cargar()"
            (activar)="abrir($event)"
          />
        </div>
        <app-pie-paginacion
          [pagina]="pagina()"
          [total]="total()"
          [tamano]="filas.tamano()"
          [cargando]="cargando()"
          elementos="autorizaciones"
          (ir)="irA($event)"
        />
      }
      <ng-template #celdaAbrir let-a>
        <button
          uiBoton
          tamano="compacto"
          type="button"
          variante="fantasma"
          [attr.aria-label]="'Abrir la solicitud de ' + a.solicitante.nombre"
          (click)="abrir(a)"
        >
          Abrir
        </button>
      </ng-template>
    </section>
  `,
  styleUrls: ['../compartido/estilos.css', '../compartido/estilos-control.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Autorizaciones {
  private readonly api = inject(AutorizacionesServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly sesion = inject(SesionServicio);

  protected readonly filas = inject(FilasServicio);
  protected readonly puedeVer = computed(() => puedeAutorizar(this.sesion.permisos()));
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());

  protected readonly datos = signal<readonly Autorizacion[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorUi | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  protected readonly estado = signal<FiltroDeEstado>('pendiente');

  /** Diseño 2026-12: «Todos» quita el filtro de estado (el servidor trae todas sin `estado`). */
  protected readonly opcionesEstado: { valor: FiltroDeEstado; etiqueta: string }[] = [
    { valor: 'todos', etiqueta: 'Todos' },
    ...(Object.keys(ETIQUETA_ESTADO_AUTORIZACION) as EstadoAutorizacion[]).map((valor) => ({
      valor,
      etiqueta: ETIQUETA_ESTADO_AUTORIZACION[valor],
    })),
  ];

  private readonly celdaAbrir = viewChild<TemplateRef<{ $implicit: Autorizacion }>>('celdaAbrir');
  protected readonly columnas = computed<ColumnaTabla<Autorizacion>[]>(() => [
    { clave: 'accion', encabezado: 'Acción', peso: 3, valor: (a) => textoDeSolicitud(a) },
    {
      clave: 'detalles',
      encabezado: 'Detalle',
      peso: 4,
      valor: (a) => resumenDeDetalles(a.detalles),
    },
    {
      clave: 'solicitante',
      encabezado: 'Solicitante',
      valor: (a) => a.solicitante.nombre,
      peso: 2,
    },
    {
      clave: 'valorSolicitado',
      encabezado: 'Valor',
      tipo: 'cifra',
      valor: (a) => textoDeValorConUnidad(a.valorSolicitado, a.unidad),
    },
    {
      clave: 'solicitadaEn',
      encabezado: 'Solicitada',
      valor: (a) => formatearFechaHora(a.solicitadaEn),
      peso: 2,
    },
    { clave: 'venceEn', encabezado: 'Vence', valor: (a) => formatearFechaHora(a.venceEn), peso: 2 },
    { clave: 'estado', encabezado: 'Estado', valor: (a) => ETIQUETA_ESTADO_AUTORIZACION[a.estado] },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaAbrir() },
  ]);
  protected readonly claveFila = (a: Autorizacion) => a.id;

  private consulta = 0;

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
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.listar({
      estado: this.estado() === 'todos' ? null : (this.estado() as EstadoAutorizacion),
      pagina: this.pagina(),
      tamano: this.filas.tamano(),
    });
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (r.ok) {
      this.datos.set(r.valor.datos);
      this.total.set(r.valor.total);
    } else {
      this.datos.set([]);
      this.error.set(r.error);
    }
  }

  protected cambiarEstado(valor: FiltroDeEstado | null): void {
    if (!valor || valor === this.estado()) return;
    this.estado.set(valor);
    this.pagina.set(1);
    void this.cargar();
  }

  protected irA(pagina: number): void {
    if (pagina < 1 || pagina === this.pagina()) return;
    this.pagina.set(pagina);
    void this.cargar();
  }

  protected async abrir(autorizacion: Autorizacion): Promise<void> {
    const ref = this.superposicion.abrirPanel<boolean, Autorizacion>(AutorizacionDetalle, {
      titulo: `Solicitud de ${autorizacion.solicitante.nombre}`,
      datos: autorizacion,
      ancho: 'amplio',
    });
    await firstValueFrom(ref.cerrado);
    void this.cargar();
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
