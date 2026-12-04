import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { IntentoLogico, SesionServicio, tienePermiso } from '@nucleo';
import { CatalogoServicio } from '@nucleo/catalogo';
import { InventariosServicio } from '@nucleo/inventarios';
import type { Conteo, ErrorDeApi, TipoDeConteo, Ubicacion } from '@nucleo/inventarios';
import { Aviso, Boton, DATOS_SUPERPOSICION, NotificacionServicio, RefSuperposicion } from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';
import { SelectorConcepto } from '../catalogo/selector-concepto';
import { PERMISOS_INV } from './permisos';
import { SelectorAlmacen } from './selector-almacen';

const TIPOS: OpcionSelector<TipoDeConteo>[] = [
  { valor: 'completo', etiqueta: 'Completo (todo lo que tiene saldo)' },
  { valor: 'ciclico', etiqueta: 'Cíclico (productos o ubicación elegidos)' },
];

/**
 * Abrir un conteo (IT-030; SPEC-INV-002 §5.1, FR-INV-008). Completo toma todo lo que tiene saldo en el almacén (o en la
 * ubicación); cíclico exige productos o una ubicación. Al abrir, el servidor toma la foto de la existencia: la captura
 * es a ciegas. Un producto no puede estar en dos conteos abiertos del mismo almacén.
 */
@Component({
  selector: 'app-conteo-nuevo',
  imports: [Aviso, Boton, Selector, SelectorAlmacen, SelectorConcepto],
  template: `
    <form class="formulario" novalidate (submit)="abrir($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          @if (conteoEnCurso(); as id) {
            <span class="ayuda" data-conteo-en-curso>{{
              conteoCerrado()
                ? 'Autorice o cancele primero el conteo ' + id
                : 'Conteo en curso: ' + id
            }}</span>
          }
        </ui-aviso>
      }
      <app-selector-almacen etiqueta="Almacén" [error]="errorAlmacen()" [(valor)]="almacen" />
      <ui-selector etiqueta="Tipo de conteo" [opciones]="tipos" [(valor)]="tipo" />
      <ui-selector
        etiqueta="Ubicación"
        marcador="Todo el almacén"
        [opciones]="opcionesUbicacion()"
        [(valor)]="ubicacionId"
      />
      @if (tipo() === 'ciclico' && puedeBuscarConceptos()) {
        <app-selector-concepto etiqueta="Agregar producto al conteo" [(valor)]="nuevo" />
        <button uiBoton type="button" data-agregar [disabled]="!nuevo()" (click)="agregar()">
          Agregar producto
        </button>
        <ul class="coincidencias" aria-label="Productos del conteo">
          @for (c of conceptos(); track c.id) {
            <li>
              <span>{{ c.texto }}</span>
              <button
                uiBoton
                type="button"
                variante="fantasma"
                [attr.aria-label]="'Quitar ' + c.texto"
                (click)="quitar(c.id)"
              >
                Quitar
              </button>
            </li>
          }
        </ul>
      }
      @if (errorAlcance()) {
        <p class="ayuda" role="alert" data-error-alcance>{{ errorAlcance() }}</p>
      }
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(undefined)">
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
          Abrir conteo
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ConteoNuevo {
  private readonly api = inject(InventariosServicio);
  private readonly catalogo = inject(CatalogoServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<Conteo>>(RefSuperposicion);
  protected readonly datos = inject(DATOS_SUPERPOSICION, { optional: true });
  private readonly intento = new IntentoLogico();

  protected readonly tipos = TIPOS;
  protected readonly almacen = signal<string | null>(null);
  protected readonly tipo = signal<TipoDeConteo | null>('completo');
  protected readonly ubicacionId = signal<string | null>('');
  protected readonly ubicaciones = signal<readonly Ubicacion[]>([]);
  protected readonly nuevo = signal<string | null>(null);
  protected readonly conceptos = signal<readonly { id: string; texto: string }[]>([]);
  protected readonly errorAlmacen = signal<string | null>(null);
  protected readonly errorAlcance = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly puedeBuscarConceptos = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.consultarConceptos),
  );
  protected readonly opcionesUbicacion = computed<OpcionSelector[]>(() => [
    { valor: '', etiqueta: 'Todo el almacén' },
    ...this.ubicaciones()
      .filter((u) => u.activo)
      .map((u) => ({ valor: u.id, etiqueta: `${u.clave} · ${u.nombre}` })),
  ]);
  protected readonly conteoCerrado = computed(() => this.error()?.cuerpo?.['estado'] === 'cerrado');
  protected readonly conteoEnCurso = computed<string | null>(() => {
    const id = this.error()?.cuerpo?.['conteoId'];
    return typeof id === 'string' ? id : null;
  });

  constructor() {
    effect(() => {
      const a = this.almacen();
      untracked(() => {
        this.ubicacionId.set('');
        this.ubicaciones.set([]);
        if (a) void this.cargarUbicaciones(a);
      });
    });
  }

  private async cargarUbicaciones(almacenId: string): Promise<void> {
    const r = await this.api.listarUbicaciones({ pagina: 1, tamano: 200, almacenId, activo: true });
    if (r.ok && this.almacen() === almacenId) this.ubicaciones.set(r.valor.datos);
  }

  protected async agregar(): Promise<void> {
    const id = this.nuevo();
    if (!id || this.conceptos().some((c) => c.id === id)) return;
    this.nuevo.set(null);
    const r = await this.catalogo.obtenerConcepto(id);
    const texto = r.ok ? `${r.valor.codigo} · ${r.valor.nombre}` : id;
    this.conceptos.update((l) => [...l, { id, texto }]);
  }

  protected quitar(id: string): void {
    this.conceptos.update((l) => l.filter((c) => c.id !== id));
  }

  protected async abrir(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.error.set(null);
    const almacenId = this.almacen();
    const tipo = this.tipo();
    this.errorAlmacen.set(almacenId ? null : 'Elige el almacén.');
    const ubicacion = this.ubicacionId() || undefined;
    const ids = this.conceptos().map((c) => c.id);
    this.errorAlcance.set(
      tipo === 'ciclico' && !ubicacion && ids.length === 0
        ? 'Un conteo cíclico necesita productos o una ubicación.'
        : null,
    );
    if (!almacenId || !tipo || this.errorAlcance()) return;
    const cuerpo = {
      almacenId,
      tipo,
      ...(ubicacion ? { ubicacionId: ubicacion } : {}),
      ...(tipo === 'ciclico' && ids.length ? { conceptoIds: ids } : {}),
    };
    this.ocupado.set(true);
    const r = await this.intento.ejecutar(cuerpo, (k) => this.api.abrirConteo(cuerpo, k));
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar(`Conteo ${r.valor.folio} abierto`);
    this.ref.cerrar(r.valor);
  }
}
