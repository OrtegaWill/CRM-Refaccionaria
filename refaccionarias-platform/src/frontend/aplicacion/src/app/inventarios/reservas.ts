import {
  ChangeDetectionStrategy,
  Component,
  TemplateRef,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { IntentoLogico, SesionServicio, tienePermiso } from '@nucleo';
import { InventariosServicio } from '@nucleo/inventarios';
import type { ErrorDeApi, EstadoDeReserva, Reserva } from '@nucleo/inventarios';
import { Aviso, Boton, Insignia, NotificacionServicio, SuperposicionServicio } from '@ui';
import { ColumnaTabla, Segmentado } from '@ui/pesados';
import { mostrarFecha } from '../ter-cat/comun';
import { pedirMotivo } from '../ter-cat/motivo';
import { AlmacenesDeInv } from './almacenes.servicio';
import { cantidad, concepto, persona } from './comun-inv';
import { ListaInv } from './lista-inv';
import { PERMISOS_INV } from './permisos';
import { SelectorAlmacen } from './selector-almacen';

/** Filtro «Estado de la reserva»: los estados de la fila más «Todas» (`estado=todos`, PR 687). */
type FiltroDeEstado = EstadoDeReserva | 'todos';
const ESTADOS: readonly { valor: FiltroDeEstado; etiqueta: string }[] = [
  { valor: 'activa', etiqueta: 'Activas' },
  { valor: 'consumida', etiqueta: 'Consumidas' },
  { valor: 'liberada', etiqueta: 'Liberadas' },
  { valor: 'todos', etiqueta: 'Todas' },
];
const TONO: Record<EstadoDeReserva, 'correcto' | 'neutra' | 'advertencia'> = {
  activa: 'correcto',
  consumida: 'neutra',
  liberada: 'advertencia',
};

/**
 * Reservas (IT-030; SPEC-INV-001 §5.1, FR-INV-006): quién tiene reservado qué. Una reserva no es una salida
 * (BR-INV-004): no mueve la existencia. No hay alta por la interfaz (reservar es solo el contrato en proceso) ni borrado;
 * liberar pide `inv.reserva.liberar` y un motivo, libera lo pendiente y avisa al documento dueño con su evento. El origen
 * viaja como texto opaco: el folio lo tiene el módulo dueño.
 */
@Component({
  selector: 'app-reservas',
  imports: [Aviso, Boton, Insignia, ListaInv, Segmentado, SelectorAlmacen],
  template: `
    <app-lista-inv
      titulo="Reservas"
      etiquetaTabla="Reservas"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para consultar las reservas"
      [revision]="revision()"
      [tituloVacio]="('No hay reservas ' + textoEstado()).trim()"
      descripcionVacio="Una reserva nace con un documento que aparta existencia; aquí solo se consultan y se liberan."
      elementos="reservas"
    >
      <div filtros class="herramientas">
        <ui-segmentado
          etiqueta="Estado de la reserva"
          [opciones]="estados"
          [valor]="estado()"
          (valorChange)="cambiarEstado($event)"
        />
        <app-selector-almacen
          etiqueta="Almacén"
          marcador="Todos los almacenes"
          [conTodos]="true"
          [(valor)]="almacen"
        />
        <label class="casilla-fila">
          <input
            class="casilla"
            type="checkbox"
            data-vencidas
            [checked]="vencidas()"
            (change)="vencidas.set($any($event.target).checked)"
          />
          Solo vencidas
        </label>
      </div>
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-accion>{{ e.mensaje }}</ui-aviso>
      }
    </app-lista-inv>
    <ng-template #celdaConcepto let-r>{{ nombre(r) }}</ng-template>
    <ng-template #celdaAlmacen let-r>{{ almacenes.nombre(r.almacenId) }}</ng-template>
    <ng-template #celdaEstado let-r>
      <ui-insignia [tono]="tono(r.estado)" [texto]="etiquetaEstado(r.estado)" />
    </ng-template>
    <ng-template #celdaOrigen let-r>
      <code>{{ r.origen.tipo }}</code> {{ r.origen.id }}
    </ng-template>
    <ng-template #celdaAcciones let-r>
      @if (puedeLiberar() && r.estado === 'activa') {
        <button
          uiBoton
          type="button"
          variante="fantasma"
          tamano="compacto"
          [attr.aria-label]="'Liberar reserva de ' + nombre(r)"
          [disabled]="ocupado()"
          (click)="liberar(r)"
        >
          Liberar
        </button>
      }
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Reservas {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly almacenes = inject(AlmacenesDeInv);
  private readonly lista = viewChild(ListaInv);

  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.consultar),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly puedeLiberar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.liberarReserva),
  );

  protected readonly estados = ESTADOS;
  protected readonly estado = signal<FiltroDeEstado>('activa');
  protected readonly almacen = signal<string | null>('');
  protected readonly vencidas = signal(false);
  protected readonly revision = computed(
    () => `${this.estado()}|${this.almacen() ?? ''}|${this.vencidas()}`,
  );
  protected readonly textoEstado = computed(() =>
    this.estado() === 'todos'
      ? ''
      : (ESTADOS.find((e) => e.valor === this.estado())?.etiqueta.toLowerCase() ?? ''),
  );
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);

  private readonly celdaConcepto = viewChild<TemplateRef<{ $implicit: Reserva }>>('celdaConcepto');
  private readonly celdaAlmacen = viewChild<TemplateRef<{ $implicit: Reserva }>>('celdaAlmacen');
  private readonly celdaEstado = viewChild<TemplateRef<{ $implicit: Reserva }>>('celdaEstado');
  private readonly celdaOrigen = viewChild<TemplateRef<{ $implicit: Reserva }>>('celdaOrigen');
  private readonly celdaAcciones = viewChild<TemplateRef<{ $implicit: Reserva }>>('celdaAcciones');
  protected nombre = concepto;
  protected tono = (e: EstadoDeReserva) => TONO[e];
  protected etiquetaEstado = (e: EstadoDeReserva) =>
    ESTADOS.find((x) => x.valor === e)?.etiqueta.replace(/s$/, '') ?? e;

  protected readonly columnas = computed<ColumnaTabla<Reserva>[]>(() => [
    { clave: 'concepto', encabezado: 'Producto', peso: 3, plantilla: this.celdaConcepto() },
    { clave: 'almacen', encabezado: 'Almacén', peso: 2, plantilla: this.celdaAlmacen() },
    {
      clave: 'cantidad',
      encabezado: 'Reservado',
      tipo: 'cifra',
      valor: (r) => cantidad(r.cantidad),
    },
    {
      clave: 'consumida',
      encabezado: 'Consumido',
      tipo: 'cifra',
      valor: (r) => cantidad(r.cantidadConsumida),
    },
    {
      clave: 'pendiente',
      encabezado: 'Pendiente',
      tipo: 'cifra',
      valor: (r) => cantidad(r.pendiente),
    },
    {
      clave: 'vigencia',
      encabezado: 'Vigente hasta',
      valor: (r) => (r.vigenteHasta ? mostrarFecha(r.vigenteHasta) : 'Sin vigencia'),
    },
    { clave: 'estado', encabezado: 'Estado', plantilla: this.celdaEstado() },
    { clave: 'origen', encabezado: 'Origen', peso: 2, plantilla: this.celdaOrigen() },
    { clave: 'creada', encabezado: 'Creada por', valor: (r) => persona(r.creadaPor) },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaAcciones() },
  ]);
  protected readonly claveFila = (r: Reserva) => r.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarReservas({
      ...p,
      estado: this.estado(),
      almacenId: this.almacen() || null,
      vencidas: this.vencidas(),
    });

  protected cambiarEstado(v: FiltroDeEstado | null): void {
    if (v) this.estado.set(v);
  }

  /** Libera lo pendiente con motivo; lo ya consumido no se revierte (BR-INV-012). */
  protected async liberar(r: Reserva): Promise<void> {
    if (!this.puedeLiberar() || this.ocupado()) return;
    const motivo = await pedirMotivo(this.superposicion, {
      titulo: 'Liberar reserva',
      mensaje:
        'Se libera lo pendiente de la reserva y se avisa al documento que la pidió. Lo ya consumido no se revierte.',
      textoConfirmar: 'Liberar reserva',
      obligatorio: true,
    });
    if (!motivo) return;
    this.error.set(null);
    this.ocupado.set(true);
    const res = await new IntentoLogico().ejecutar({ motivo, v: r.version }, (k) =>
      this.api.liberarReserva(r.id, motivo, r.version, k),
    );
    this.ocupado.set(false);
    if (!res.ok) {
      this.error.set(res.error);
      // Perdida la respuesta o cambiada la versión, la fila puede estar vieja: se vuelve a leer (IT-162, H5).
      this.lista()?.recargar();
      return;
    }
    this.notificaciones.mostrar('Reserva liberada');
    this.lista()?.recargar();
  }
}
