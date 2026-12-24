import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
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
import { AtajosServicio, SesionServicio, tienePermiso } from '@nucleo';
import type { ErrorUi } from '@nucleo/administracion';
import { ControlServicio, Parametro } from '@nucleo/control';
import { Aviso, Boton, EstadoVacio, SuperposicionServicio } from '@ui';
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
import { ETIQUETA_NIVEL, simplificarTexto, textoDeValor } from '../compartido/etiquetas';
import { PERMISO_PARAMETROS } from '../compartido/permisos';
import { PiePaginacion } from '../compartido/pie-paginacion';
import { ReferenciasServicio, TEXTO_DE_REFERENCIA } from '../compartido/referencias.servicio';
import { ParametroEdicion } from './parametro-edicion';

/** El máximo que admite el servidor (catalogo-api §1): para buscar hay que leer la lista completa. */
const TAMANO_AL_BUSCAR = 200;
const TODOS = '';

/**
 * Parámetros (IT-020, alcance 5; SPEC-CORE-002 §5.1): la lista por módulo con el valor efectivo y su
 * nivel, y la edición por nivel en un panel. Los módulos para filtrar son los que trae la lista (el
 * contrato no tiene una consulta de módulos).
 *
 * Buscador por nombre o código (IT-076): la ruta no filtra por texto, así que al empezar a buscar se
 * leen todas las páginas del módulo elegido y se filtra aquí; al borrar vuelve la lista paginada.
 */
@Component({
  selector: 'app-parametros',
  imports: [
    AjusteFilas,
    InterruptorFilas,
    Aviso,
    Boton,
    Busqueda,
    EstadoVacio,
    PiePaginacion,
    Selector,
    Tabla,
  ],
  template: `
    <section class="pagina" aria-labelledby="titulo-parametros">
      <header class="encabezado">
        <h2 id="titulo-parametros">Parámetros</h2>
      </header>

      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para editar parámetros">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        <div class="herramientas">
          <ui-busqueda
            etiqueta="Buscar por nombre o código"
            marcador="Buscar por nombre o código"
            atajo="Alt+B"
            [retardo]="0"
            [valor]="texto()"
            (valorChange)="buscar($event)"
            (accion)="abrirUnico($event)"
            (keydown.escape)="buscar('')"
          />
          <ui-selector
            etiqueta="Módulo"
            [opciones]="opcionesModulo()"
            [valor]="modulo()"
            (valorChange)="cambiarModulo($event)"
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
            etiqueta="Parámetros"
            [columnas]="columnas()"
            [filas]="visibles()"
            [claveFila]="claveFila"
            [cargando]="cargando()"
            [tituloVacio]="
              buscando() ? 'Ningún parámetro coincide' : 'No hay parámetros en este módulo'
            "
            [descripcionVacio]="
              buscando() ? 'Prueba con otro nombre o código.' : 'Elige otro módulo.'
            "
            [varianteVacio]="buscando() ? 'sin-resultados' : 'sin-datos'"
            [accionVacio]="buscando() ? 'Borrar búsqueda' : 'Ver todos los módulos'"
            (accionVacioElegida)="buscando() ? buscar('') : cambiarModulo('')"
            (activar)="abrir($event)"
          />
        </div>
        @if (buscando()) {
          <p role="status" data-coincidencias>{{ resumen() }}</p>
        } @else {
          <app-pie-paginacion
            [pagina]="pagina()"
            [total]="total()"
            [tamano]="filas.tamano()"
            [cargando]="cargando()"
            elementos="parámetros"
            (ir)="irA($event)"
          />
        }
      }
      <ng-template #celdaEditar let-p>
        <button
          uiBoton
          tamano="compacto"
          type="button"
          variante="fantasma"
          [attr.aria-label]="'Editar ' + p.codigo"
          (click)="abrir(p)"
        >
          Editar
        </button>
      </ng-template>
    </section>
  `,
  styleUrls: ['../compartido/estilos.css', '../compartido/estilos-control.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Parametros {
  private readonly api = inject(ControlServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly referencias = inject(ReferenciasServicio);
  /** Los nombres de lo que eligen los parámetros que apuntan a un registro: la tabla nunca muestra un identificador. */
  private readonly nombres = signal<ReadonlyMap<string, string>>(new Map());
  /** Por parámetro: si ya se leyeron sus opciones o si la consulta falló. */
  private readonly leidos = signal<ReadonlyMap<string, boolean>>(new Map());

  protected readonly filas = inject(FilasServicio);
  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISO_PARAMETROS),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());

  protected readonly datos = signal<readonly Parametro[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorUi | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  protected readonly modulo = signal<string>(TODOS);
  protected readonly texto = signal('');
  protected readonly buscando = computed(() => this.texto().trim() !== '');
  protected readonly visibles = computed(() => {
    const q = simplificarTexto(this.texto().trim());
    if (!q) return this.datos();
    return this.datos().filter((p) => simplificarTexto(`${p.codigo} ${p.descripcion}`).includes(q));
  });
  protected readonly resumen = computed(() => {
    if (this.cargando()) return 'Buscando…';
    const n = this.visibles().length;
    return n === 1 ? '1 parámetro coincide' : `${n} parámetros coinciden`;
  });
  private readonly busqueda = viewChild(Busqueda);
  /** Módulos vistos en las listas cargadas: el contrato no trae una consulta de módulos. */
  private readonly modulos = signal<readonly string[]>([]);

  protected readonly opcionesModulo = computed<OpcionSelector[]>(() => [
    { valor: TODOS, etiqueta: 'Todos los módulos' },
    ...this.modulos().map((m) => ({ valor: m, etiqueta: m.toUpperCase() })),
  ]);

  private readonly celdaEditar = viewChild<TemplateRef<{ $implicit: Parametro }>>('celdaEditar');
  protected readonly columnas = computed<ColumnaTabla<Parametro>[]>(() => [
    { clave: 'codigo', encabezado: 'Parámetro', tipo: 'codigo', peso: 3 },
    { clave: 'descripcion', encabezado: 'Descripción', peso: 4 },
    {
      clave: 'valorEfectivo',
      encabezado: 'Valor efectivo',
      valor: (p) => this.textoDelValor(p),
      peso: 2,
    },
    {
      clave: 'nivelEfectivo',
      encabezado: 'Nivel',
      valor: (p) => ETIQUETA_NIVEL[p.nivelEfectivo] ?? p.nivelEfectivo,
      peso: 2,
    },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaEditar() },
  ]);
  protected readonly claveFila = (p: Parametro) => p.codigo;
  private consulta = 0;

  constructor() {
    recargarAlCambiarTamano(() => {
      if (!this.puedeVer()) return;
      this.pagina.set(1);
      void this.cargar();
    });
    const quitarAtajo = inject(AtajosServicio).registrar({
      tecla: 'Alt+B',
      alcance: 'pantalla',
      descripcion: 'Buscar parámetro',
      accion: () => this.busqueda()?.enfocar(),
    });
    inject(DestroyRef).onDestroy(quitarAtajo);
    effect(() => {
      if (this.puedeVer()) untracked(() => void this.cargar());
    });
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.consulta;
    const completa = this.buscando();
    this.cargando.set(true);
    this.error.set(null);
    const leidos: Parametro[] = [];
    let pagina = completa ? 1 : this.pagina();
    for (;;) {
      const r = await this.api.listarParametros({
        pagina,
        tamano: completa ? TAMANO_AL_BUSCAR : this.filas.tamano(),
        modulo: this.modulo() || undefined,
      });
      if (mia !== this.consulta) return;
      if (!r.ok) {
        this.cargando.set(false);
        this.datos.set([]);
        this.error.set(r.error);
        return;
      }
      leidos.push(...r.valor.datos);
      if (!completa) this.total.set(r.valor.total);
      if (!completa || r.valor.datos.length === 0 || leidos.length >= r.valor.total) break;
      pagina++;
    }
    this.cargando.set(false);
    this.datos.set(leidos);
    const vistos = new Set([...this.modulos(), ...leidos.map((p) => p.modulo)]);
    this.modulos.set([...vistos].sort());
    void this.cargarNombres(leidos);
  }

  /** Solo al empezar o al terminar de buscar se vuelve a leer: entre una tecla y otra se filtra lo leído. */
  protected buscar(texto: string): void {
    const antes = this.buscando();
    this.texto.set(texto);
    if (antes === this.buscando()) return;
    this.datos.set([]);
    void this.cargar();
  }

  /** Enter en el buscador abre la coincidencia cuando es una sola y la lista ya está completa. */
  protected abrirUnico(texto: string): void {
    this.buscar(texto);
    const [unico, ...mas] = this.visibles();
    if (this.buscando() && !this.cargando() && unico && mas.length === 0) void this.abrir(unico);
  }

  private textoDelValor(p: Parametro): string {
    const v = p.valorEfectivo;
    if (!p.referencia || typeof v !== 'string') return textoDeValor(v);
    if (v === '') return 'Sin elegir';
    const nombre = this.nombres().get(v);
    if (nombre !== undefined) return nombre;
    const leido = this.leidos().get(p.codigo);
    if (leido === undefined) return TEXTO_DE_REFERENCIA.consultando;
    return leido ? TEXTO_DE_REFERENCIA.noDisponible : TEXTO_DE_REFERENCIA.sinLeer;
  }

  /** Pide al módulo dueño los nombres de lo elegido en cada parámetro de referencia de la página. */
  private async cargarNombres(lista: readonly Parametro[]): Promise<void> {
    for (const p of lista) {
      if (!p.referencia || p.nivelesPermitidos.length === 0) continue;
      const r = await this.referencias.opcionesDeParametro(p.codigo, p.nivelesPermitidos[0]);
      this.leidos.update((m) => new Map([...m, [p.codigo, r.ok]]));
      if (r.ok)
        this.nombres.update(
          (m) => new Map([...m, ...r.valor.datos.map((o) => [o.id, o.nombre] as const)]),
        );
    }
  }

  protected cambiarModulo(valor: string | null): void {
    const nuevo = valor ?? TODOS;
    if (nuevo === this.modulo()) return;
    this.modulo.set(nuevo);
    this.pagina.set(1);
    void this.cargar();
  }

  protected irA(pagina: number): void {
    if (pagina < 1 || pagina === this.pagina()) return;
    this.pagina.set(pagina);
    void this.cargar();
  }

  protected async abrir(parametro: Parametro): Promise<void> {
    const ref = this.superposicion.abrirPanel<boolean, Parametro>(ParametroEdicion, {
      titulo: `Parámetro ${parametro.codigo}`,
      datos: parametro,
      ancho: 'amplio',
    });
    await firstValueFrom(ref.cerrado);
    void this.cargar();
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
