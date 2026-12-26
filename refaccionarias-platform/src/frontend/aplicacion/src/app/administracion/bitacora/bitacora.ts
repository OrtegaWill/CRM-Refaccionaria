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
import { SesionServicio, formatearFechaHora, tienePermiso } from '@nucleo';
import { AdministracionServicio, type ErrorUi } from '@nucleo/administracion';
import { ControlServicio, RegistroDeBitacora } from '@nucleo/control';
import { Aviso, Boton, Campo, EstadoVacio, SuperposicionServicio } from '@ui';
import {
  AjusteFilas,
  ColumnaTabla,
  FilasServicio,
  InterruptorFilas,
  OpcionSelector,
  Selector,
  Tabla,
  recargarAlCambiarTamano,
} from '@ui/pesados';
import { PERMISO_BITACORA } from '../compartido/permisos';
import { PiePaginacion } from '../compartido/pie-paginacion';
import { BitacoraDetalle } from './bitacora-detalle';
import { DIAS_MAXIMOS_DE_BITACORA, aTextoDeFecha, validarRango } from './rango';

/** Rango con el que abre la pantalla: los últimos 7 días. */
const DIAS_INICIALES = 7;
/** El servidor exige un GUID en `usuarioId` (un nombre da 400): se valida antes de consultar (IT-721). */
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/**
 * Bitácora (IT-020, alcance 4; SPEC-CORE-002 §5.1): consulta con un rango de fechas obligatorio de 31
 * días como máximo y filtros por usuario, entidad y acción. El detalle muestra la diferencia entre los
 * valores anteriores y los nuevos. **Solo lectura**: la pantalla y su servicio no tienen ninguna acción
 * de cambio ni de borrado (el servidor responde 405 a cualquier otra).
 */
@Component({
  selector: 'app-bitacora',
  imports: [
    AjusteFilas,
    InterruptorFilas,
    Aviso,
    Boton,
    Campo,
    EstadoVacio,
    PiePaginacion,
    Selector,
    Tabla,
  ],
  template: `
    <section class="pagina" aria-labelledby="titulo-bitacora">
      <header class="encabezado">
        <h2 id="titulo-bitacora">Bitácora</h2>
      </header>

      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para consultar la bitácora">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        <form class="herramientas" novalidate (submit)="consultar($event)">
          <div class="campo-nativo">
            <label for="bitacora-desde">Desde</label>
            <input
              id="bitacora-desde"
              type="datetime-local"
              [value]="desde()"
              (input)="desde.set(valorDe($event))"
            />
          </div>
          <div class="campo-nativo">
            <label for="bitacora-hasta">Hasta</label>
            <input
              id="bitacora-hasta"
              type="datetime-local"
              [value]="hasta()"
              (input)="hasta.set(valorDe($event))"
            />
          </div>
          @if (puedeListarUsuarios()) {
            <!-- Diseño 2026-12 (pedido de Will): el usuario se elige en un combo donde se escribe su nombre. -->
            <ui-selector
              etiqueta="Usuario"
              marcador="Todos los usuarios"
              [opciones]="opcionesUsuario()"
              [buscable]="true"
              [valor]="usuarioId()"
              (valorChange)="usuarioId.set($event ?? '')"
            />
          } @else {
            <ui-campo
              etiqueta="Usuario (identificador)"
              [(valor)]="usuarioId"
              [error]="errorUsuario()"
            />
          }
          <ui-campo etiqueta="Entidad" [(valor)]="entidad" />
          <ui-campo etiqueta="Acción" [(valor)]="accion" />
          @if (conFiltros()) {
            <!-- Diseño 2026-12 (pedido de Will): volver a «Todos» de un golpe; el rango se queda. -->
            <button uiBoton type="button" data-quitar-filtros (click)="quitarFiltros()">
              Quitar filtros
            </button>
          }
          <button uiBoton type="submit" variante="primario" [disabled]="cargando()">
            Consultar
          </button>
          <ui-interruptor-filas />
        </form>
        <p class="ayuda">El rango es obligatorio y de {{ dias }} días como máximo.</p>
        @if (errorRango(); as e) {
          <ui-aviso tono="advertencia" data-error-rango>{{ e }}</ui-aviso>
        }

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
            etiqueta="Registros de bitácora"
            [columnas]="columnas()"
            [filas]="datos()"
            [claveFila]="claveFila"
            [cargando]="cargando()"
            tituloVacio="No hay registros en ese rango"
            descripcionVacio="Cambia el rango o los filtros."
            varianteVacio="sin-resultados"
            accionVacio="Consultar de nuevo"
            (accionVacioElegida)="consultar()"
            (activar)="abrir($event)"
          />
        </div>
        <app-pie-paginacion
          [pagina]="pagina()"
          [total]="total()"
          [tamano]="filas.tamano()"
          [cargando]="cargando()"
          elementos="registros"
          (ir)="irA($event)"
        />
      }
      <ng-template #celdaVer let-r>
        <button
          uiBoton
          tamano="compacto"
          type="button"
          variante="fantasma"
          [attr.aria-label]="'Ver el detalle de ' + r.accion + ' de ' + r.usuario.nombre"
          (click)="abrir(r)"
        >
          Ver
        </button>
      </ng-template>
    </section>
  `,
  styleUrls: ['../compartido/estilos.css', '../compartido/estilos-control.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Bitacora {
  private readonly api = inject(ControlServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly sesion = inject(SesionServicio);

  protected readonly dias = DIAS_MAXIMOS_DE_BITACORA;
  protected readonly filas = inject(FilasServicio);
  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISO_BITACORA),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());

  protected readonly desde = signal(
    aTextoDeFecha(new Date(Date.now() - DIAS_INICIALES * 86_400_000)),
  );
  protected readonly hasta = signal(aTextoDeFecha(new Date()));
  protected readonly usuarioId = signal('');
  protected readonly entidad = signal('');
  protected readonly accion = signal('');
  protected readonly errorRango = signal<string | null>(null);
  protected readonly errorUsuario = signal<string | null>(null);

  /** Diseño 2026-12: quien administra usuarios elige al usuario por nombre; sin ese permiso, se escribe su identificador. */
  private readonly administracion = inject(AdministracionServicio);
  protected readonly puedeListarUsuarios = computed(() =>
    tienePermiso(this.sesion.permisos(), 'core.usuario.administrar'),
  );
  private readonly usuarios = signal<readonly { id: string; nombre: string }[]>([]);
  protected readonly opcionesUsuario = computed<OpcionSelector[]>(() => [
    { valor: '', etiqueta: 'Todos los usuarios' },
    ...this.usuarios().map((u) => ({ valor: u.id, etiqueta: u.nombre })),
  ]);
  protected readonly conFiltros = computed(
    () => !!(this.usuarioId().trim() || this.entidad().trim() || this.accion().trim()),
  );

  protected readonly datos = signal<readonly RegistroDeBitacora[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorUi | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);

  private readonly celdaVer = viewChild<TemplateRef<{ $implicit: RegistroDeBitacora }>>('celdaVer');
  protected readonly columnas = computed<ColumnaTabla<RegistroDeBitacora>[]>(() => [
    {
      clave: 'creadoEn',
      encabezado: 'Fecha',
      valor: (r) => formatearFechaHora(r.creadoEn),
      peso: 2,
    },
    { clave: 'usuario', encabezado: 'Usuario', valor: (r) => r.usuario.nombre, peso: 2 },
    { clave: 'accion', encabezado: 'Acción', tipo: 'codigo', peso: 2 },
    { clave: 'entidad', encabezado: 'Entidad', peso: 2 },
    { clave: 'acciones', encabezado: 'Detalle', plantilla: this.celdaVer() },
  ]);
  protected readonly claveFila = (r: RegistroDeBitacora) => r.id;

  private consulta = 0;
  /** El rango y los filtros con los que se hizo la última consulta: la paginación no usa lo que se está escribiendo. */
  private vigente: {
    desde: string;
    hasta: string;
    usuarioId: string;
    entidad: string;
    accion: string;
  } | null = null;

  constructor() {
    recargarAlCambiarTamano(() => {
      if (!this.puedeVer()) return;
      this.pagina.set(1);
      void this.cargar();
    });
    effect(() => {
      if (this.puedeVer()) untracked(() => this.consultarInicial());
    });
    effect(() => {
      if (this.puedeVer() && this.puedeListarUsuarios())
        untracked(() => void this.cargarUsuarios());
    });
  }

  private async cargarUsuarios(): Promise<void> {
    const r = await this.administracion.listarUsuarios({ pagina: 1, tamano: 200, estado: null });
    if (r.ok) this.usuarios.set(r.valor.datos.map((u) => ({ id: u.id, nombre: u.nombre })));
  }

  /** Diseño 2026-12: usuario, entidad y acción a «Todos» y consulta de nuevo con el mismo rango. */
  protected quitarFiltros(): void {
    this.usuarioId.set('');
    this.entidad.set('');
    this.accion.set('');
    this.errorUsuario.set(null);
    this.consultar();
  }

  protected valorDe(e: Event): string {
    return (e.target as HTMLInputElement).value;
  }

  private consultarInicial(): void {
    if (this.vigente === null) this.consultar();
  }

  protected consultar(evento?: Event): void {
    evento?.preventDefault();
    const v = validarRango(this.desde(), this.hasta());
    if ('error' in v) {
      this.errorRango.set(v.error);
      return;
    }
    this.errorRango.set(null);
    const usuario = this.usuarioId().trim();
    if (usuario && !GUID.test(usuario)) {
      this.errorUsuario.set('Escribe el identificador completo del usuario');
      return;
    }
    this.errorUsuario.set(null);
    this.vigente = {
      desde: v.rango.desde,
      hasta: v.rango.hasta,
      usuarioId: usuario,
      entidad: this.entidad().trim(),
      accion: this.accion().trim(),
    };
    this.pagina.set(1);
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    const f = this.vigente;
    if (!f) return;
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.consultarBitacora({
      desde: f.desde,
      hasta: f.hasta,
      usuarioId: f.usuarioId || undefined,
      entidad: f.entidad || undefined,
      accion: f.accion || undefined,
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

  protected irA(pagina: number): void {
    if (pagina < 1 || pagina === this.pagina()) return;
    this.pagina.set(pagina);
    void this.cargar();
  }

  protected abrir(registro: RegistroDeBitacora): void {
    this.superposicion.abrirPanel<void, RegistroDeBitacora>(BitacoraDetalle, {
      titulo: `Registro de ${registro.usuario.nombre}`,
      datos: registro,
      ancho: 'amplio',
    });
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
