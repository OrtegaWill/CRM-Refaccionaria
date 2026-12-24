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
import { CrmServicio, type ErrorDeApi, type Prospecto } from '@nucleo/crm';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { tienePermiso } from '@nucleo/sesion/permisos';
import { Aviso, Boton, EstadoVacio, Insignia, SuperposicionServicio } from '@ui';
import {
  AjusteFilas,
  ColumnaTabla,
  FilasServicio,
  InterruptorFilas,
  Segmentado,
  Tabla,
  recargarAlCambiarTamano,
} from '@ui/pesados';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { fechaCorta } from './etiquetas';
import { PERMISOS_CRM, puedeLeerEmbudo } from './permisos';
import { ProspectoFicha, type DatosDeProspectoFicha } from './prospecto-ficha';
import { ProspectoNuevo, type UsarExistente } from './prospecto-nuevo';

type Filtro = 'todos' | 'sin-convertir' | 'convertidos';

/**
 * Lista de prospectos (SPEC-CRM-002 §6.1; US-CRM-010). El servidor decide qué se ve (lo registrado o a cargo; con
 * `consultar_todas`, la sucursal) y si un prospecto ya es cliente. Un error nunca se pinta como lista vacía.
 * Origen y calificación son texto libre: su lista y escala son pendientes de dato.
 */
@Component({
  selector: 'app-crm-prospectos',
  imports: [
    AjusteFilas,
    Aviso,
    Boton,
    EstadoVacio,
    Insignia,
    InterruptorFilas,
    PiePaginacion,
    Segmentado,
    Tabla,
  ],
  template: `
    <section class="pagina" aria-labelledby="titulo-prospectos">
      <header class="encabezado">
        <h2 id="titulo-prospectos">Prospectos</h2>
        @if (puedeEscribir()) {
          <button uiBoton type="button" variante="primario" data-nuevo (click)="nuevo()">
            Nuevo prospecto
          </button>
        }
      </header>

      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para ver los prospectos">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        <div class="herramientas">
          <ui-segmentado
            etiqueta="Estado de los prospectos"
            [opciones]="opciones"
            [valor]="filtro()"
            (valorChange)="cambiar($event)"
          />
          <ui-interruptor-filas />
        </div>
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            <button uiBoton type="button" data-reintentar (click)="cargar()">Reintentar</button>
          </ui-aviso>
        } @else {
          <!-- Diseño 2026-12: la tabla llena el alto libre, se desplaza sola y su encabezado queda fijo. -->
          <div class="contenedor-tabla ajustada" uiAjusteFilas>
            <ui-tabla
              [ajustar]="filas.ajustar()"
              [desplazar]="!filas.ajustar()"
              etiqueta="Prospectos"
              [columnas]="columnas()"
              [filas]="datos()"
              [claveFila]="claveFila"
              [cargando]="cargando()"
              [tituloVacio]="
                filtro() === 'todos' ? 'Aún no hay prospectos.' : 'Nada coincide. Quite filtros.'
              "
              [varianteVacio]="filtro() === 'todos' ? 'sin-datos' : 'sin-resultados'"
              [accionVacio]="filtro() === 'todos' ? '' : 'Quitar filtros'"
              (accionVacioElegida)="cambiar('todos')"
              (activar)="abrir($event.tercero.id, $event)"
            />
          </div>
          <app-pie-paginacion
            [pagina]="pagina()"
            [total]="total()"
            [tamano]="filas.tamano()"
            [cargando]="cargando()"
            elementos="prospectos"
            (ir)="irA($event)"
          />
        }
      }
      <ng-template #celdaEstado let-p>
        @if (p.convertidoEn) {
          <ui-insignia tono="correcto" texto="Cliente" />
        } @else {
          <ui-insignia tono="informacion" texto="Prospecto" />
        }
      </ng-template>
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', './estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Prospectos {
  private readonly api = inject(CrmServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly sesion = inject(SesionServicio);

  protected readonly filas = inject(FilasServicio);
  protected readonly sinPermiso = computed(
    () => this.sesion.permisosListos() && !puedeLeerEmbudo(this.sesion.permisos()),
  );
  protected readonly puedeVer = computed(
    () => this.sesion.permisosListos() && puedeLeerEmbudo(this.sesion.permisos()),
  );
  protected readonly puedeEscribir = computed(
    () =>
      this.sesion.permisosListos() &&
      tienePermiso(this.sesion.permisos(), PERMISOS_CRM.administrarOportunidades),
  );

  protected readonly filtro = signal<Filtro>('todos');
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  protected readonly datos = signal<readonly Prospecto[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly opciones = [
    { valor: 'todos' as Filtro, etiqueta: 'Todos' },
    { valor: 'sin-convertir' as Filtro, etiqueta: 'Sin convertir' },
    { valor: 'convertidos' as Filtro, etiqueta: 'Convertidos' },
  ];

  private readonly celdaEstado = viewChild<TemplateRef<{ $implicit: Prospecto }>>('celdaEstado');
  protected readonly columnas = computed<ColumnaTabla<Prospecto>[]>(() => [
    { clave: 'nombre', encabezado: 'Nombre', peso: 3, valor: (p) => p.tercero.nombre },
    { clave: 'origen', encabezado: 'Origen', peso: 2, valor: (p) => p.origen ?? '' },
    { clave: 'calificacion', encabezado: 'Calificación', valor: (p) => p.calificacion ?? '' },
    {
      clave: 'registrado',
      encabezado: 'Registrado',
      tipo: 'codigo',
      valor: (p) => fechaCorta(p.registradoEn),
    },
    { clave: 'estado', encabezado: 'Estado', peso: 2, minimo: 4, plantilla: this.celdaEstado() },
  ]);
  protected readonly claveFila = (p: Prospecto) => p.tercero.id;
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
    const f = this.filtro();
    const r = await this.api.listarProspectos({
      pagina: this.pagina(),
      tamano: this.filas.tamano(),
      ...(f === 'todos' ? {} : { convertido: f === 'convertidos' }),
    });
    // Una respuesta vieja que llega tarde no pisa a la última consulta.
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

  private recargar(): void {
    this.pagina.set(1);
    void this.cargar();
  }

  protected cambiar(v: Filtro | null): void {
    if (!v || v === this.filtro()) return;
    this.filtro.set(v);
    this.recargar();
  }

  protected irA(pagina: number): void {
    if (pagina < 1 || pagina === this.pagina()) return;
    this.pagina.set(pagina);
    void this.cargar();
  }

  protected async nuevo(): Promise<void> {
    const ref = this.superposicion.abrirPanel<Prospecto | UsarExistente | 'sin-confirmar', object>(
      ProspectoNuevo,
      { titulo: 'Nuevo prospecto', datos: {} },
    );
    const r = await firstValueFrom(ref.cerrado);
    if (!r) return;
    if (typeof r === 'object' && 'existente' in r) {
      await this.abrir(r.existente);
      return;
    }
    this.recargar();
  }

  protected async abrir(id: string, prospecto?: Prospecto): Promise<void> {
    const ref = this.superposicion.abrirPanel<Prospecto, DatosDeProspectoFicha>(ProspectoFicha, {
      titulo: 'Prospecto',
      datos: { id, ...(prospecto ? { prospecto } : {}) },
    });
    // Algo cambió (corregir o convertir): se vuelve a pedir lo que el servidor dice ahora.
    if (await firstValueFrom(ref.cerrado)) this.recargar();
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
