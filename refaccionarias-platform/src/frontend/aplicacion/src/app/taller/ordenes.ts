import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { tienePermiso } from '@nucleo/sesion/permisos';
import { TallerServicio, type ErrorDeApi, type OrdenResumen } from '@nucleo/taller';
import { Aviso, Boton } from '@ui';
import {
  AjusteFilas,
  Busqueda,
  ColumnaTabla,
  FilasServicio,
  InterruptorFilas,
  OpcionSelector,
  Selector,
  Tabla,
  recargarAlCambiarTamano,
} from '@ui/pesados';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { ESTADOS_DE_ORDEN, estadoLegible, fechaHora } from './etiquetas';
import { PERMISOS_TAL } from './permisos';

/**
 * Lista mínima de órdenes para llegar a la ficha (SPEC-TAL-001 §6.1, punto 8; el tablero es de OC-27). Busca con `q`
 * (folio, cliente, identificador, placa o número de serie). Sin «tal.orden.abrir» no hay «Recibir unidad».
 */
@Component({
  selector: 'app-taller-ordenes',
  imports: [AjusteFilas, InterruptorFilas, Aviso, Boton, Busqueda, PiePaginacion, Selector, Tabla],
  template: `
    <section class="pagina" aria-labelledby="titulo-ordenes">
      <header class="encabezado">
        <h2 id="titulo-ordenes">Órdenes de servicio</h2>
        @if (puedeAbrir()) {
          <button uiBoton type="button" variante="primario" data-recibir (click)="recibir()">
            Recibir unidad
          </button>
        }
      </header>
      @if (sinPermiso()) {
        <ui-aviso tono="peligro" data-sin-permiso>No tienes permiso para ver las órdenes.</ui-aviso>
      } @else {
        <div class="herramientas">
          <ui-busqueda
            etiqueta="Buscar orden"
            marcador="Folio, cliente, placa o número de serie"
            [(valor)]="q"
            (buscar)="buscar($event)"
            (accion)="buscar($event)"
          />
          <!-- Diseño 2026-12: filtro por estado, con «Todos» primero (sin filtro, como siempre). -->
          <ui-selector
            etiqueta="Estado de la orden"
            [opciones]="opcionesEstado"
            [valor]="estado()"
            (valorChange)="elegirEstado($event)"
          />
        </div>
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            <button uiBoton type="button" data-reintentar (click)="cargar()">Reintentar</button>
          </ui-aviso>
        } @else {
          <div class="fila-controles"><ui-interruptor-filas /></div>
          <div class="contenedor-tabla ajustada" uiAjusteFilas>
            <ui-tabla
              [ajustar]="filas.ajustar()"
              [desplazar]="!filas.ajustar()"
              etiqueta="Órdenes de servicio"
              [columnas]="columnas"
              [filas]="datos()"
              [claveFila]="claveFila"
              [cargando]="cargando()"
              [tituloVacio]="q() ? 'Nada coincide con la búsqueda.' : 'Todavía no hay órdenes.'"
              [descripcionVacio]="q() ? null : 'Use «Recibir unidad» para abrir la primera.'"
              [varianteVacio]="q() ? 'sin-resultados' : 'sin-datos'"
              accionVacio=""
              (activar)="abrir($event)"
            />
          </div>
          <app-pie-paginacion
            [pagina]="pagina()"
            [total]="total()"
            [tamano]="filas.tamano()"
            [cargando]="cargando()"
            elementos="órdenes"
            (ir)="irA($event)"
          />
        }
      }
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', './estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Ordenes {
  private readonly api = inject(TallerServicio);
  private readonly router = inject(Router);
  private readonly sesion = inject(SesionServicio);

  protected readonly filas = inject(FilasServicio);
  protected readonly q = signal('');
  /** Diseño 2026-12: «todos» (sin filtro), «abiertas» o un estado de la orden. */
  protected readonly estado = signal('todos');
  protected readonly opcionesEstado: OpcionSelector[] = [
    { valor: 'todos', etiqueta: 'Todos' },
    { valor: 'abiertas', etiqueta: 'Abiertas' },
    ...ESTADOS_DE_ORDEN.map((e) => ({ valor: e, etiqueta: estadoLegible(e) })),
  ];
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  protected readonly datos = signal<readonly OrdenResumen[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly sinPermiso = computed(
    () =>
      this.sesion.permisosListos() && !tienePermiso(this.sesion.permisos(), PERMISOS_TAL.consultar),
  );
  protected readonly puedeAbrir = computed(
    () => this.sesion.permisosListos() && tienePermiso(this.sesion.permisos(), PERMISOS_TAL.abrir),
  );

  protected readonly columnas: ColumnaTabla<OrdenResumen>[] = [
    { clave: 'folio', encabezado: 'Folio', tipo: 'codigo' },
    { clave: 'estado', encabezado: 'Estado', valor: (o) => estadoLegible(o.estado) },
    { clave: 'cliente', encabezado: 'Cliente', peso: 2, valor: (o) => o.cliente.nombre },
    {
      clave: 'unidad',
      encabezado: 'Unidad',
      peso: 2,
      valor: (o) => [o.unidad.identificador, o.unidad.descripcion].filter(Boolean).join(' · '),
    },
    { clave: 'motivo', encabezado: 'Motivo', peso: 3, valor: (o) => o.motivoIngreso },
    { clave: 'creado', encabezado: 'Recibida', valor: (o) => fechaHora(o.creadoEn) },
    {
      clave: 'aceptacion',
      encabezado: 'Aceptación',
      valor: (o) => (o.sinAceptacion ? 'Sin aceptación' : 'Aceptada'),
    },
  ];
  protected readonly claveFila = (o: OrdenResumen) => o.id;

  private consulta = 0;

  constructor() {
    recargarAlCambiarTamano(() => {
      this.pagina.set(1);
      void this.cargar();
    });
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const q = this.q().trim();
    const r = await this.api.listarOrdenes({
      pagina: this.pagina(),
      tamano: this.filas.tamano(),
      ...(q ? { q } : {}),
      ...(this.estado() === 'abiertas'
        ? { abiertas: true }
        : this.estado() !== 'todos'
          ? { estado: this.estado() }
          : {}),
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

  protected elegirEstado(v: string | null): void {
    const nuevo = v ?? 'todos';
    if (nuevo === this.estado()) return;
    this.estado.set(nuevo);
    this.pagina.set(1);
    void this.cargar();
  }

  /** Al dejar de escribir y también con Enter (que cancela la espera del campo): se busca lo escrito en ese momento. */
  protected buscar(texto?: string): void {
    if (texto !== undefined) this.q.set(texto);
    this.pagina.set(1);
    void this.cargar();
  }

  protected irA(p: number): void {
    this.pagina.set(p);
    void this.cargar();
  }

  protected abrir(o: OrdenResumen): void {
    void this.router.navigate(['/taller/ordenes', o.id]);
  }

  protected recibir(): void {
    void this.router.navigate(['/taller/recepcion']);
  }
}
