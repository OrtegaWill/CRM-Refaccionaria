import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { SesionServicio, tienePermiso, IntentoLogico } from '@nucleo';
import { InventariosServicio } from '@nucleo/inventarios';
import type { ErrorDeApi, ProductoAlmacen } from '@nucleo/inventarios';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { SelectorConcepto } from '../catalogo/selector-concepto';
import { esMenor } from '@nucleo/comun/decimal';
import {
  aCantidad,
  conMensajeDeConflicto,
  concepto,
  distintoDecimal,
  errorDeCantidad,
} from './comun-inv';
import { PERMISOS_INV } from './permisos';
import { SelectorAlmacen } from './selector-almacen';

/** Los valores del formulario como texto; vacío significa «sin definir». */
const aTexto = (n: number | null | undefined) => (n === null || n === undefined ? '' : String(n));

/**
 * Mínimo, punto de reorden y máximo de un producto en un almacén (IT-030; SPEC-INV-002 §5.1, FR-INV-015). Los umbrales
 * reales son del negocio: nada se siembra ni se propone, y vacío es «sin definir» (`null`). Se exige mínimo ≤ punto de
 * reorden ≤ máximo cuando vienen (el servidor lo vigila también). `PUT` crea sin `version` y actualiza con ella; manda solo
 * lo que cambió y lo vaciado va como `null`; no hay borrado.
 */
@Component({
  selector: 'app-minimo-formulario',
  imports: [Aviso, Boton, Campo, SelectorAlmacen, SelectorConcepto],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          @if (ahora(); as a) {
            <span class="ayuda" data-ahora>{{ a }}</span>
          }
        </ui-aviso>
      }
      @if (datos.registro) {
        <p class="texto" data-concepto>
          <strong>{{ nombre() }}</strong> · {{ datos.almacenTexto }}
        </p>
      } @else {
        @if (puedeBuscarConceptos()) {
          <app-selector-concepto
            etiqueta="Producto"
            [error]="errorConcepto()"
            [(valor)]="conceptoId"
          />
        } @else {
          <ui-aviso tono="advertencia" data-sin-catalogo>
            Para elegir un producto necesita el permiso de consultar el catálogo.
          </ui-aviso>
        }
        <app-selector-almacen etiqueta="Almacén" [error]="errorAlmacen()" [(valor)]="almacenId" />
      }
      @if (buscando()) {
        <p class="ayuda" role="status" data-buscando>Buscando los umbrales vigentes…</p>
      }
      @if (falloAlBuscar(); as m) {
        <ui-aviso tono="peligro" data-error-vigente>
          No se pudieron leer los umbrales vigentes. {{ m }}
          <button uiBoton type="button" data-reintentar-vigente (click)="reintentarVigente()">
            Reintentar
          </button>
        </ui-aviso>
      }
      <ui-campo
        etiqueta="Mínimo"
        [(valor)]="minimo"
        [error]="errorMinimo()"
        [deshabilitado]="camposBloqueados()"
      />
      <ui-campo
        etiqueta="Punto de reorden"
        [(valor)]="reorden"
        [error]="errorReorden()"
        [deshabilitado]="camposBloqueados()"
      />
      <ui-campo
        etiqueta="Máximo"
        [(valor)]="maximo"
        [error]="errorMaximo()"
        [deshabilitado]="camposBloqueados()"
      />
      <p class="ayuda">Déjelo vacío si el negocio aún no define ese valor.</p>
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(false)">
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario" [disabled]="ocupado() || sinVigente()">
          Guardar
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MinimoFormulario {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as {
    registro: ProductoAlmacen | null;
    almacenTexto?: string;
  };
  private readonly intento = new IntentoLogico();
  /** El registro vigente (el recibido o el que se encontró al elegir producto y almacén). */
  private readonly vigente = signal<ProductoAlmacen | null>(this.datos.registro);

  protected readonly puedeBuscarConceptos = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.consultarConceptos),
  );
  protected readonly nombre = computed(() =>
    this.datos.registro ? concepto(this.datos.registro) : '',
  );
  protected readonly conceptoId = signal<string | null>(null);
  protected readonly almacenId = signal<string | null>(null);
  protected readonly minimo = signal(aTexto(this.datos.registro?.minimo));
  protected readonly reorden = signal(aTexto(this.datos.registro?.puntoReorden));
  protected readonly maximo = signal(aTexto(this.datos.registro?.maximo));
  protected readonly errorConcepto = signal<string | null>(null);
  protected readonly errorAlmacen = signal<string | null>(null);
  protected readonly errorMinimo = signal<string | null>(null);
  protected readonly errorReorden = signal<string | null>(null);
  protected readonly errorMaximo = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  /** Se está leyendo el registro de la pareja elegida. */
  protected readonly buscando = signal(false);
  protected readonly falloAlBuscar = signal<string | null>(null);
  /** No se sabe qué hay hoy para la pareja elegida: no se puede guardar. */
  protected readonly sinVigente = computed(() => this.buscando() || this.falloAlBuscar() !== null);
  /** En un alta, los umbrales se escriben cuando ya se sabe qué hay para el producto y el almacén. */
  protected readonly camposBloqueados = computed(
    () => !this.datos.registro && (!this.conceptoId() || !this.almacenId() || this.sinVigente()),
  );
  private busqueda = 0;

  constructor() {
    // Al elegir producto y almacén se busca si ya tiene registro, para actualizarlo con su `version`.
    effect(() => {
      const c = this.conceptoId();
      const a = this.almacenId();
      if (this.datos.registro) return;
      untracked(() => this.cambiarPareja(c, a));
    });
  }

  /** Nada de la pareja anterior sirve para la nueva: ni su `version` ni sus valores. */
  private cambiarPareja(conceptoId: string | null, almacenId: string | null): void {
    this.busqueda++;
    this.vigente.set(null);
    this.minimo.set('');
    this.reorden.set('');
    this.maximo.set('');
    this.error.set(null);
    this.falloAlBuscar.set(null);
    this.buscando.set(false);
    if (conceptoId && almacenId) void this.buscarVigente(conceptoId, almacenId);
  }

  protected reintentarVigente(): void {
    this.cambiarPareja(this.conceptoId(), this.almacenId());
  }

  private async buscarVigente(conceptoId: string, almacenId: string): Promise<void> {
    const mia = this.busqueda;
    this.buscando.set(true);
    const r = await this.api.listarProductosAlmacen({
      pagina: 1,
      tamano: 1,
      conceptoId,
      almacenId,
    });
    if (mia !== this.busqueda) return;
    this.buscando.set(false);
    if (!r.ok) {
      this.falloAlBuscar.set(r.error.mensaje);
      return;
    }
    const previo = r.valor.datos[0] ?? null;
    this.vigente.set(previo);
    this.minimo.set(aTexto(previo?.minimo));
    this.reorden.set(aTexto(previo?.puntoReorden));
    this.maximo.set(aTexto(previo?.maximo));
  }

  private async releerVigente(conceptoId: string, almacenId: string): Promise<void> {
    const r = await this.api.listarProductosAlmacen({
      pagina: 1,
      tamano: 1,
      conceptoId,
      almacenId,
    });
    if (r.ok) this.vigente.set(r.valor.datos[0] ?? null);
  }

  /** Lo que dejó la otra persona, para ver los dos números. */
  protected readonly ahora = computed(() => {
    const v = this.vigente();
    return v && this.error()?.codigo === 'core.version_obsoleta'
      ? `Ahora: mínimo ${v.minimo ?? 'sin definir'}, punto de reorden ${v.puntoReorden ?? 'sin definir'}, máximo ${v.maximo ?? 'sin definir'}.`
      : null;
  });

  /** Vacío es `null`; un valor mal escrito es `undefined`. */
  private valor(texto: string): number | null | undefined {
    if (!texto.trim()) return null;
    return aCantidad(texto) ?? undefined;
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado() || this.sinVigente()) return;
    this.error.set(null);
    const registro = this.vigente();
    const conceptoId = this.datos.registro?.conceptoId ?? this.conceptoId();
    const almacenId = this.datos.registro?.almacenId ?? this.almacenId();
    this.errorConcepto.set(conceptoId ? null : 'Elija el producto.');
    this.errorAlmacen.set(almacenId ? null : 'Elija el almacén.');
    const min = this.valor(this.minimo());
    const reo = this.valor(this.reorden());
    const max = this.valor(this.maximo());
    const mal = (t: string) =>
      errorDeCantidad(t, 'Escriba un número de cero en adelante, con hasta cuatro decimales.');
    this.errorMinimo.set(min === undefined ? mal(this.minimo()) : null);
    this.errorReorden.set(reo === undefined ? mal(this.reorden()) : null);
    this.errorMaximo.set(max === undefined ? mal(this.maximo()) : null);
    if (!conceptoId || !almacenId || min === undefined || reo === undefined || max === undefined)
      return;
    // Mínimo ≤ punto de reorden ≤ máximo, cuando vienen (T10).
    const orden = [min, reo, max].filter((n): n is number => n !== null);
    if (orden.some((n, i) => i > 0 && esMenor(n, orden[i - 1]))) {
      this.errorMaximo.set('Se exige mínimo, punto de reorden y máximo en ese orden.');
      return;
    }
    const actual = registro ?? { minimo: null, puntoReorden: null, maximo: null };
    const cuerpo = {
      conceptoId,
      almacenId,
      ...(distintoDecimal(min, actual.minimo) ? { minimo: min } : {}),
      ...(distintoDecimal(max, actual.maximo) ? { maximo: max } : {}),
      ...(distintoDecimal(reo, actual.puntoReorden) ? { puntoReorden: reo } : {}),
      ...(registro?.version !== undefined ? { version: registro.version } : {}),
    };
    if (
      !distintoDecimal(min, actual.minimo) &&
      !distintoDecimal(max, actual.maximo) &&
      !distintoDecimal(reo, actual.puntoReorden)
    ) {
      this.ref.cerrar(false);
      return;
    }
    this.ocupado.set(true);
    const r = await this.intento.ejecutar(cuerpo, (k) =>
      this.api.guardarProductoAlmacen(cuerpo, k),
    );
    if (!r.ok) {
      // Otra persona cambió los umbrales: se vuelve a leer su `version` y sus valores, lo escrito se conserva y solo se
      // enviará lo que difiera de lo nuevo. Nada se reenvía solo.
      if (r.error.codigo === 'core.version_obsoleta')
        await this.releerVigente(conceptoId, almacenId);
      this.ocupado.set(false);
      this.error.set(
        conMensajeDeConflicto(
          r.error,
          'Otra persona cambió estos umbrales mientras usted los editaba. Ya se volvieron a leer: revise lo que usted escribió y guarde de nuevo.',
        ),
      );
      return;
    }
    this.ocupado.set(false);
    this.notificaciones.mostrar('Mínimos y máximos guardados');
    this.ref.cerrar(true);
  }
}
