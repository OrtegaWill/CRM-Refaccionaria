import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  TemplateRef,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { IntentoLogico, SesionServicio, tienePermiso } from '@nucleo';
import { AutomotrizServicio, mensajeDeFila } from '@nucleo/automotriz';
import type { ErrorDeApi, EstadoDeVersion, VersionDeCatalogo } from '@nucleo/automotriz';
import { Aviso, Boton, Campo, Insignia, NotificacionServicio, SuperposicionServicio } from '@ui';
import type { TonoInsignia } from '@ui';
import { ColumnaTabla } from '@ui/pesados';
import { confirmar } from '../administracion/compartido/confirmacion';
import { INTERVALO_AVANCE_MS } from '../catalogo/importacion';
import { ListaInv } from '../inventarios/lista-inv';
import { aEntero, mostrarFecha } from '../ter-cat/comun';
import { DescarteDeVersion } from './descarte-de-version';
import { DetalleDeVersion } from './detalle-de-version';
import { PERMISOS_AUT } from './permisos';
import { TablaDeResumen } from './tabla-de-resumen';
import { detalleDeError } from './valores';

/** El estado de una versión en palabras y con su tono: nunca solo color. */
const ESTADOS: Readonly<Record<EstadoDeVersion, { texto: string; tono: TonoInsignia }>> = {
  cargando: { texto: 'Cargando', tono: 'informacion' },
  incompleta: { texto: 'Incompleta', tono: 'advertencia' },
  conErrores: { texto: 'Con errores', tono: 'peligro' },
  validada: { texto: 'Validada: lista para activar', tono: 'correcto' },
  activa: { texto: 'Activa', tono: 'correcto' },
  reemplazada: { texto: 'Reemplazada', tono: 'neutra' },
  descartada: { texto: 'Descartada', tono: 'neutra' },
};

/**
 * Versiones del catálogo automotriz (SPEC-AUT-001 §5.1 y §6.4; FR-AUT-003, BR-AUT-005), con `aut.catalogo.importar`.
 * Cargar un paquete **ya es la simulación**: nada cambia a la vista hasta que la versión se activa. El número de versión
 * lo escribe quien carga. Con errores no se puede activar (§7); una carga interrumpida queda «incompleta» y se reanuda
 * reenviando el mismo archivo o se descarta. Activar reemplaza a la versión activa en un solo paso y no hay retroceso: para
 * volver se carga un paquete con número mayor (DEC-123). El formato del paquete es del negocio y está pendiente: la
 * pantalla no restringe la extensión y dice por fila lo que el servidor rechaza.
 */
@Component({
  selector: 'app-versiones',
  imports: [Aviso, Boton, Campo, Insignia, ListaInv, TablaDeResumen],
  template: `
    <app-lista-inv
      titulo="Versiones del catálogo"
      etiquetaTabla="Versiones del catálogo"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para importar el catálogo"
      [revision]="revision()"
      tituloVacio="Todavía no hay versiones"
      descripcionVacio="Carga el primer paquete del catálogo."
      varianteVacio="sin-datos"
      elementos="versiones"
      (activar)="detalle($event)"
    >
      <section filtros class="seccion">
        <details
          class="carga"
          data-carga
          [open]="abierta()"
          (toggle)="abierta.set($any($event.target).open)"
        >
          <summary class="texto" data-abrir-carga><strong>Cargar una versión</strong></summary>
          <p class="texto" data-ayuda>
            Cargar un paquete no cambia nada a la vista: la versión queda lista y se activa después,
            en un solo paso. Si la carga se interrumpe, reenvía el mismo archivo para continuar.
          </p>
          @if (error(); as e) {
            <ui-aviso tono="peligro" data-error>
              {{ e.mensaje }}
              @for (d of detalle2(); track d) {
                <span class="ayuda" data-detalle>{{ d }}</span>
              }
            </ui-aviso>
          }
          <div class="formulario">
            <label for="archivo-version">Paquete del catálogo</label>
            <input
              id="archivo-version"
              type="file"
              data-archivo
              (change)="elegir($any($event.target).files)"
            />
            <ui-campo etiqueta="Número de versión" [(valor)]="numero" [error]="errorNumero()" />
            <div class="acciones">
              <button
                uiBoton
                type="button"
                variante="primario"
                data-cargar
                [disabled]="!archivo() || ocupado()"
                (click)="cargar()"
              >
                Cargar versión
              </button>
            </div>
          </div>
        </details>
        @if (resultado(); as r) {
          @if (r.estado === 'cargando') {
            <ui-aviso tono="informacion" titulo="Cargando en segundo plano" data-procesando>
              Avance: {{ r.avance ?? 0 }} % ({{ r.filasProcesadas }} de {{ r.totalFilas }} filas).
              Puedes quedarte en esta pantalla; se actualiza sola.
            </ui-aviso>
          } @else {
            <ui-aviso
              [tono]="tonoDeAviso(r.estado)"
              [titulo]="'Versión ' + r.numero + ': ' + estado(r.estado).texto"
              data-resultado
            >
              {{ r.nombreArchivo }}: {{ r.totalFilas }} filas, {{ r.filasProcesadas }} procesadas,
              {{ r.filasConError }} con error.
              @if (r.estado === 'validada') {
                Ya puedes activarla desde la lista.
              }
            </ui-aviso>
            <app-tabla-de-resumen [resumen]="r.resumen" />
            @if (r.errores.length > 0) {
              <table class="tabla-simple" aria-label="Errores por fila">
                <thead>
                  <tr>
                    <th scope="col">Sección</th>
                    <th scope="col">Fila</th>
                    <th scope="col">Columna</th>
                    <th scope="col">Error</th>
                  </tr>
                </thead>
                <tbody>
                  @for (e of r.errores; track $index) {
                    <tr data-fila-error>
                      <td>{{ e.seccion }}</td>
                      <td>{{ e.fila }}</td>
                      <td>{{ e.columna ?? '' }}</td>
                      <td>{{ mensajeFila(e.codigo, e.mensaje) }}</td>
                    </tr>
                  }
                </tbody>
              </table>
              @if (r.filasConError > r.errores.length) {
                <p class="ayuda" data-hay-mas>
                  Se muestran los primeros {{ r.errores.length }} errores. Abre la versión desde la
                  lista para verlos todos.
                </p>
              }
            }
          }
        }
        <h3>Versiones</h3>
      </section>
    </app-lista-inv>
    <ng-template #celdaEstado let-v>
      <ui-insignia [tono]="estado(v.estado).tono" [texto]="estado(v.estado).texto" />
    </ng-template>
    <ng-template #celdaAcciones let-v>
      <button
        uiBoton
        type="button"
        variante="fantasma"
        tamano="compacto"
        [attr.aria-label]="'Ver el detalle de la versión ' + v.numero"
        (click)="detalle(v)"
      >
        Detalle
      </button>
      @if (v.estado === 'validada') {
        <button
          uiBoton
          type="button"
          variante="primario"
          data-activar
          [attr.aria-label]="'Activar la versión ' + v.numero"
          (click)="activar(v)"
        >
          Activar
        </button>
      }
      @if (v.estado === 'incompleta') {
        <span class="ayuda" data-reanudar>Reenvía el mismo archivo para continuar</span>
      }
      @if (puedeDescartar(v)) {
        <button
          uiBoton
          type="button"
          variante="fantasma"
          tamano="compacto"
          data-descartar
          [attr.aria-label]="'Descartar la versión ' + v.numero"
          (click)="descartar(v)"
        >
          Descartar
        </button>
      }
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Versiones {
  private readonly api = inject(AutomotrizServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly intervalo = inject(INTERVALO_AVANCE_MS);
  private readonly intentoCarga = new IntentoLogico();
  private readonly intentoActivar = new IntentoLogico();
  protected readonly activando = signal(false);

  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_AUT.importar),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly estado = (e: EstadoDeVersion) =>
    ESTADOS[e] ?? { texto: e, tono: 'neutra' as const };
  protected readonly mensajeFila = mensajeDeFila;
  protected tonoDeAviso(
    e: EstadoDeVersion,
  ): 'correcto' | 'advertencia' | 'peligro' | 'informacion' {
    const t = ESTADOS[e]?.tono;
    return t === 'neutra' || t === undefined ? 'informacion' : t;
  }

  /** La carga va plegada: a 720 px el formulario ocupaba toda la pantalla y la lista quedaba fuera de vista. */
  protected readonly abierta = signal(false);
  protected readonly archivo = signal<File | null>(null);
  protected readonly numero = signal('');
  protected readonly errorNumero = signal<string | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly detalle2 = signal<string[]>([]);
  protected readonly resultado = signal<VersionDeCatalogo | null>(null);
  protected readonly revision = signal(0);
  private temporizador: ReturnType<typeof setTimeout> | null = null;

  private readonly celdaEstado =
    viewChild<TemplateRef<{ $implicit: VersionDeCatalogo }>>('celdaEstado');
  private readonly celdaAcciones =
    viewChild<TemplateRef<{ $implicit: VersionDeCatalogo }>>('celdaAcciones');
  protected readonly columnas = computed<ColumnaTabla<VersionDeCatalogo>[]>(() => [
    { clave: 'numero', encabezado: 'Versión', tipo: 'cifra' },
    { clave: 'estado', encabezado: 'Estado', peso: 5, plantilla: this.celdaEstado() },
    { clave: 'nombreArchivo', encabezado: 'Archivo', peso: 2 },
    {
      clave: 'filas',
      encabezado: 'Filas',
      tipo: 'cifra',
      peso: 3,
      valor: (v) =>
        `${v.filasProcesadas} de ${v.totalFilas}${v.filasConError > 0 ? ` · ${v.filasConError} con error` : ''}`,
    },
    {
      clave: 'creadoEn',
      encabezado: 'Cargada',
      peso: 2,
      valor: (v) => mostrarFecha(v.creadoEn),
    },
    {
      clave: 'activadaEn',
      encabezado: 'Activada',
      peso: 2,
      valor: (v) => mostrarFecha(v.activadaEn),
    },
    { clave: 'acciones', encabezado: 'Acciones', peso: 8, plantilla: this.celdaAcciones() },
  ]);
  protected readonly claveFila = (v: VersionDeCatalogo) => v.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarVersiones(p);

  constructor() {
    inject(DestroyRef).onDestroy(() => this.detenerAvance());
  }

  protected puedeDescartar(v: VersionDeCatalogo): boolean {
    return v.estado === 'incompleta' || v.estado === 'conErrores' || v.estado === 'validada';
  }

  protected elegir(archivos: FileList | null): void {
    this.archivo.set(archivos?.[0] ?? null);
    this.resultado.set(null);
    this.error.set(null);
    this.detenerAvance();
  }

  private detenerAvance(): void {
    if (this.temporizador !== null) clearTimeout(this.temporizador);
    this.temporizador = null;
  }

  /** Una carga de más de 5,000 filas responde 202: se consulta su avance hasta que termine. */
  private vigilar(id: string): void {
    this.detenerAvance();
    this.temporizador = setTimeout(async () => {
      this.temporizador = null;
      const r = await this.api.obtenerVersion(id, { pagina: 1, tamano: 100 });
      if (!r.ok) {
        this.error.set(r.error);
        return;
      }
      this.resultado.set(r.valor);
      if (r.valor.estado === 'cargando') this.vigilar(id);
      else this.revision.update((n) => n + 1);
    }, this.intervalo);
  }

  protected async cargar(): Promise<void> {
    const a = this.archivo();
    if (!a || this.ocupado()) return;
    this.error.set(null);
    this.detalle2.set([]);
    const n = aEntero(this.numero());
    if (n === null || n < 1) {
      this.errorNumero.set('Escribe el número de la versión: un entero mayor que cero.');
      return;
    }
    this.errorNumero.set(null);
    this.ocupado.set(true);
    // El cuerpo de la carga es el archivo y el número: el mismo intento reutiliza la misma clave.
    const huella = `${a.name}|${a.size}|${a.lastModified}|${n}`;
    const r = await this.intentoCarga.ejecutar(huella, (k) => this.api.cargarVersion(a, n, k));
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      this.detalle2.set(detalleDeError(r.error.cuerpo));
      return;
    }
    this.resultado.set(r.valor);
    this.revision.update((x) => x + 1);
    if (r.valor.estado === 'cargando') this.vigilar(r.valor.id);
  }

  protected async detalle(v: VersionDeCatalogo): Promise<void> {
    await firstValueFrom(
      this.superposicion.abrirPanel<void, { id: string }>(DetalleDeVersion, {
        titulo: `Versión ${v.numero}`,
        datos: { id: v.id },
        ancho: 'amplio',
      }).cerrado,
    );
  }

  protected async activar(v: VersionDeCatalogo): Promise<void> {
    const si = await confirmar(this.superposicion, {
      titulo: 'Activar la versión',
      mensaje: `¿Activar la versión ${v.numero}? Reemplaza a la versión activa en un solo paso y no hay retroceso: para volver a una anterior se carga un paquete con número mayor.`,
      textoConfirmar: 'Activar',
    });
    if (!si) return;
    if (this.activando()) return;
    this.error.set(null);
    this.detalle2.set([]);
    this.activando.set(true);
    // El intento se conserva: un reintento tras un corte o un 409 `en_proceso` usa la misma clave y el mismo cuerpo.
    const cuerpo = { id: v.id, version: v.version };
    const r = await this.intentoActivar.ejecutar(cuerpo, (k) =>
      this.api.activarVersion(v.id, v.version, k),
    );
    this.activando.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      // Un 409 dice que la versión ya cambió de estado: se vuelve a leer la lista para no operar sobre lo viejo.
      if (r.error.clase === 'conflicto') this.revision.update((n) => n + 1);
      return;
    }
    this.notificaciones.mostrar(`Versión ${v.numero} activada`);
    this.revision.update((n) => n + 1);
  }

  protected async descartar(v: VersionDeCatalogo): Promise<void> {
    const ref = this.superposicion.abrirDialogo<boolean, { version: VersionDeCatalogo }>(
      DescarteDeVersion,
      { titulo: 'Descartar versión', datos: { version: v } },
    );
    if ((await firstValueFrom(ref.cerrado)) === true) this.revision.update((n) => n + 1);
  }
}
