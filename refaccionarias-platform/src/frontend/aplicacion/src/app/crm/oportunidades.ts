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
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { firstValueFrom, map } from 'rxjs';
import {
  CrmServicio,
  type ErrorDeApi,
  type EstadoDeOportunidad,
  type Oportunidad,
} from '@nucleo/crm';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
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
import {
  ESTADO_DE_OPORTUNIDAD,
  OportunidadFicha,
  dinero,
  type DatosDeOportunidadFicha,
} from './oportunidad-ficha';
import { OportunidadNueva } from './oportunidad-nueva';
import { PERMISOS_CRM, puedeLeerEmbudo } from './permisos';
import { tienePermiso } from '@nucleo/sesion/permisos';

type Filtro = EstadoDeOportunidad | 'todas';

/**
 * Lista de oportunidades (SPEC-CRM-002 §6; US-CRM-011). Por omisión, las abiertas. El servidor decide lo que se ve (las que
 * se tienen a cargo; con `consultar_todas`, la sucursal). Los montos van con su moneda y nunca se suman entre monedas.
 * Un error nunca se pinta como lista vacía.
 */
@Component({
  selector: 'app-crm-oportunidades',
  imports: [
    AjusteFilas,
    InterruptorFilas,
    Aviso,
    Boton,
    EstadoVacio,
    Insignia,
    PiePaginacion,
    Segmentado,
    Tabla,
  ],
  template: `
    <section class="pagina" aria-labelledby="titulo-oportunidades">
      <header class="encabezado">
        <h2 id="titulo-oportunidades">Oportunidades</h2>
        @if (puedeEscribir()) {
          <button uiBoton type="button" variante="primario" data-nueva (click)="nueva()">
            Nueva oportunidad
          </button>
        }
      </header>

      @if (errorDePedido(); as e) {
        <ui-aviso tono="peligro" data-error-pedido>{{ e.mensaje }}</ui-aviso>
      }

      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para ver las oportunidades">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        <div class="herramientas">
          <ui-segmentado
            etiqueta="Estado de las oportunidades"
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
              etiqueta="Oportunidades"
              [columnas]="columnas()"
              [filas]="datos()"
              [claveFila]="claveFila"
              [cargando]="cargando()"
              [tituloVacio]="
                filtro() === 'abierta' ? 'No hay oportunidades abiertas.' : 'Nada coincide.'
              "
              [varianteVacio]="filtro() === 'abierta' ? 'sin-datos' : 'sin-resultados'"
              [accionVacio]="filtro() === 'abierta' ? '' : 'Ver las abiertas'"
              (accionVacioElegida)="cambiar('abierta')"
              (activar)="abrir($event)"
            />
          </div>
          <app-pie-paginacion
            [pagina]="pagina()"
            [total]="total()"
            [tamano]="filas.tamano()"
            [cargando]="cargando()"
            elementos="oportunidades"
            (ir)="irA($event)"
          />
        }
      }
      <ng-template #celdaEstado let-o>
        <ui-insignia [tono]="estadoDe(o.estado).tono" [texto]="estadoDe(o.estado).texto" />
      </ng-template>
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', './estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Oportunidades {
  private readonly api = inject(CrmServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly ruta = inject(ActivatedRoute);
  /** `?id=` de la dirección: el aviso «Ir al origen» (IT-634). Cada aviso se atiende una vez, aunque ya se esté aquí. */
  private readonly idEnDireccion = toSignal(this.ruta.queryParamMap.pipe(map((p) => p.get('id'))), {
    initialValue: null,
  });
  private atendido: string | null = null;

  protected readonly filas = inject(FilasServicio);
  protected readonly estadoDe = (e: EstadoDeOportunidad) => ESTADO_DE_OPORTUNIDAD[e];
  protected readonly sinPermiso = computed(
    () => this.sesion.permisosListos() && !puedeLeerEmbudo(this.sesion.permisos()),
  );
  protected readonly puedeEscribir = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_CRM.administrarOportunidades),
  );
  protected readonly puedeVer = computed(
    () => this.sesion.permisosListos() && puedeLeerEmbudo(this.sesion.permisos()),
  );

  protected readonly filtro = signal<Filtro>('abierta');
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  protected readonly datos = signal<readonly Oportunidad[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  /** Lo que devolvió el servidor al pedir la oportunidad del aviso (p. ej. 404): se dice aquí, sin ficha. */
  protected readonly errorDePedido = signal<ErrorDeApi | null>(null);
  protected readonly opciones = [
    { valor: 'abierta' as Filtro, etiqueta: 'Abiertas' },
    { valor: 'ganada' as Filtro, etiqueta: 'Ganadas' },
    { valor: 'perdida' as Filtro, etiqueta: 'Perdidas' },
    { valor: 'todas' as Filtro, etiqueta: 'Todas' },
  ];

  private readonly celdaEstado = viewChild<TemplateRef<{ $implicit: Oportunidad }>>('celdaEstado');
  protected readonly columnas = computed<ColumnaTabla<Oportunidad>[]>(() => [
    { clave: 'titulo', encabezado: 'Oportunidad', peso: 3 },
    { clave: 'cliente', encabezado: 'Cliente', peso: 2, valor: (o) => o.tercero.nombre },
    { clave: 'etapa', encabezado: 'Etapa', peso: 2, valor: (o) => o.etapa?.nombre ?? '' },
    {
      clave: 'monto',
      encabezado: 'Monto estimado',
      tipo: 'codigo',
      valor: (o) => dinero(o.montoEstimado, o.moneda),
    },
    {
      clave: 'esperada',
      encabezado: 'Esperada',
      tipo: 'codigo',
      valor: (o) => fechaCorta(o.fechaEsperada),
    },
    { clave: 'estado', encabezado: 'Estado', peso: 2, minimo: 4, plantilla: this.celdaEstado() },
  ]);
  protected readonly claveFila = (o: Oportunidad) => o.id;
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
    effect(() => {
      const id = this.idEnDireccion();
      if (id === null) {
        this.atendido = null;
        return;
      }
      if (id === this.atendido || !this.puedeVer()) return;
      this.atendido = id;
      untracked(() => void this.abrirPedido(id));
    });
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const f = this.filtro();
    const r = await this.api.listarOportunidades({
      pagina: this.pagina(),
      tamano: this.filas.tamano(),
      ...(f === 'todas' ? {} : { estado: f }),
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

  protected async nueva(): Promise<void> {
    const ref = this.superposicion.abrirPanel<Oportunidad | 'sin-confirmar', object>(
      OportunidadNueva,
      { titulo: 'Nueva oportunidad', datos: {} },
    );
    // Creada (o sin saber si se guardó): se vuelve a pedir lo que el servidor dice ahora.
    if (await firstValueFrom(ref.cerrado)) this.recargar();
  }

  protected async abrir(o: Oportunidad): Promise<void> {
    const ref = this.superposicion.abrirPanel<Oportunidad, DatosDeOportunidadFicha>(
      OportunidadFicha,
      { titulo: 'Oportunidad', datos: { id: o.id, oportunidad: o } },
    );
    // Algo cambió (avanzar, ganar o perder): se vuelve a pedir lo que el servidor dice ahora.
    if (await firstValueFrom(ref.cerrado)) this.recargar();
  }

  /** Abre la ficha del aviso: la oportunidad se pide por su id, esté o no en la página (IT-634). */
  private async abrirPedido(id: string): Promise<void> {
    this.errorDePedido.set(null);
    this.quitarIdDeLaDireccion();
    const r = await this.api.obtenerOportunidad(id);
    if (!r.ok) {
      this.errorDePedido.set(r.error);
      return;
    }
    await this.abrir(r.valor);
  }

  /** Quita el `id` de la dirección: así recargar no lo repite y el mismo aviso vuelve a abrir (IT-634, D1). */
  private quitarIdDeLaDireccion(): void {
    const arbol = this.router.parseUrl(this.router.url);
    if (!('id' in arbol.queryParams)) return;
    delete arbol.queryParams['id'];
    void this.router.navigateByUrl(arbol, { replaceUrl: true });
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
