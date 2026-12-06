import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { IntentoLogico, SesionServicio, tienePermiso } from '@nucleo';
import type { ErrorDeApi } from '@nucleo/terceros';
import {
  ClasificacionDeTercero,
  Coincidencia,
  DatosDeTerceroNuevo,
  RolDeTercero,
  TercerosServicio,
  Tercero,
  TipoPersona,
} from '@nucleo/terceros';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { OpcionSegmentada, OpcionSelector, Segmentado, Selector } from '@ui/pesados';
import { sinVacio } from '../ter-cat/comun';
import { PERMISOS_TER } from '../ter-cat/permisos';

type Modo = 'rapida' | 'completa';
export const ROLES: readonly { valor: RolDeTercero; etiqueta: string }[] = [
  { valor: 'cliente', etiqueta: 'Cliente' },
  { valor: 'proveedor', etiqueta: 'Proveedor' },
  { valor: 'prospecto', etiqueta: 'Prospecto' },
];

function nombrarRoles(roles: readonly RolDeTercero[]): string {
  return roles.length === 1 ? `el rol ${roles[0]}` : `los roles ${roles.join(' y ')}`;
}

/** El tercero con el que se terminó: la lista abre su ficha. */
export interface ResultadoDeTerceroNuevo {
  readonly id: string;
}

/**
 * Alta de un tercero (IT-024; SPEC-TER-001 §6.1 y §6.2). Alta rápida: nombre y teléfono. Alta completa: el
 * resto de los datos y los roles. Antes de guardar busca coincidencias (`buscar-duplicados`); si las hay, la
 * persona elige usar la ficha existente (agregándole el rol) o confirmar que es otra (`confirmaDistinto`).
 * Un identificador fiscal repetido nunca se confirma: solo se ofrece la ficha existente (BR-TER-001). El
 * servidor responde 409 aunque aquí no se haya visto la coincidencia (dos altas simultáneas, §8).
 */
@Component({
  selector: 'app-tercero-formulario',
  imports: [Aviso, Boton, Campo, Segmentado, Selector],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      <ui-segmentado
        etiqueta="Tipo de alta"
        [opciones]="modos"
        [valor]="modo()"
        (valorChange)="cambiarModo($event)"
      />
      <ui-campo etiqueta="Nombre" [(valor)]="nombre" [error]="errorNombre()" />
      <ui-campo etiqueta="Teléfono" tipo="tel" [(valor)]="telefono" />
      @if (modo() === 'completa') {
        <ui-segmentado
          etiqueta="Tipo de persona"
          [opciones]="tiposPersona"
          [valor]="tipoPersona()"
          (valorChange)="tipoPersona.set($event ?? 'fisica')"
        />
        <ui-campo etiqueta="Nombre comercial" [(valor)]="nombreComercial" />
        <ui-campo etiqueta="Identificador fiscal" [(valor)]="identificadorFiscal" />
        <ui-selector
          etiqueta="Clasificación"
          marcador="Sin clasificación"
          [opciones]="clasificaciones()"
          [buscable]="true"
          [(valor)]="clasificacionId"
        />
        <fieldset class="seccion">
          <legend class="titulo-seccion">Roles</legend>
          @for (r of roles; track r.valor) {
            <label class="casilla-fila">
              <input
                class="casilla"
                type="checkbox"
                [attr.data-rol]="r.valor"
                [checked]="rolesElegidos().includes(r.valor)"
                (change)="alternarRol(r.valor, $any($event.target).checked)"
              />
              {{ r.etiqueta }}
            </label>
          }
        </fieldset>
      }

      @if (coincidencias().length > 0) {
        <ui-aviso tono="advertencia" titulo="Ya hay fichas parecidas" data-duplicados>
          <ul class="coincidencias">
            @for (c of coincidencias(); track c.tercero.id) {
              <li>
                <span>
                  {{ c.tercero.nombre }}
                  @if (c.tercero.identificadorFiscal) {
                    · {{ c.tercero.identificadorFiscal }}
                  }
                  · {{ criterios(c) }}
                </span>
                <button
                  uiBoton
                  type="button"
                  data-usar
                  [disabled]="ocupado()"
                  (click)="usarExistente(c.tercero.id)"
                >
                  Usar esta ficha
                </button>
              </li>
            }
          </ul>
          @if (rolesSinPermiso().length > 0) {
            <p data-roles-sin-permiso>{{ avisoSinPermiso() }}</p>
          }
          @if (!fiscalRepetido()) {
            <button
              uiBoton
              type="button"
              variante="fantasma"
              data-es-otro
              [disabled]="ocupado()"
              (click)="crear(true)"
            >
              Es otro: crear de todos modos
            </button>
          }
        </ui-aviso>
      }

      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(undefined)">
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
          Crear tercero
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TerceroFormulario {
  private readonly api = inject(TercerosServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly sesion = inject(SesionServicio);
  protected readonly ref = inject<RefSuperposicion<ResultadoDeTerceroNuevo>>(RefSuperposicion);
  private readonly datos = inject(DATOS_SUPERPOSICION, { optional: true }) as {
    clasificaciones?: readonly ClasificacionDeTercero[];
  } | null;
  private readonly intento = new IntentoLogico();

  protected readonly roles = ROLES;
  protected readonly modos: OpcionSegmentada<Modo>[] = [
    { valor: 'rapida', etiqueta: 'Alta rápida' },
    { valor: 'completa', etiqueta: 'Alta completa' },
  ];
  protected readonly tiposPersona: OpcionSegmentada<TipoPersona>[] = [
    { valor: 'fisica', etiqueta: 'Persona física' },
    { valor: 'moral', etiqueta: 'Persona moral' },
  ];
  protected readonly clasificaciones = signal<OpcionSelector[]>(
    (this.datos?.clasificaciones ?? []).map((c) => ({ valor: c.id, etiqueta: c.nombre })),
  );

  protected readonly modo = signal<Modo>('rapida');
  protected readonly nombre = signal('');
  protected readonly telefono = signal('');
  protected readonly tipoPersona = signal<TipoPersona>('fisica');
  protected readonly nombreComercial = signal('');
  protected readonly identificadorFiscal = signal('');
  protected readonly clasificacionId = signal<string | null>(null);
  protected readonly rolesElegidos = signal<readonly RolDeTercero[]>(['cliente']);
  protected readonly errorNombre = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly coincidencias = signal<readonly Coincidencia[]>([]);
  protected readonly fiscalRepetido = signal(false);
  protected readonly ocupado = signal(false);
  /** Roles marcados que no se pueden agregar a una ficha existente (DEC-219 H-28 A). */
  protected readonly rolesSinPermiso = computed(() =>
    this.modo() === 'completa' ? this.rolesElegidos().filter((r) => !this.puedeAgregar(r)) : [],
  );
  protected readonly avisoSinPermiso = computed(() => {
    const roles = this.rolesSinPermiso();
    const verbo = roles.length === 1 ? 'no se agregará' : 'no se agregarán';
    return `Al usar una ficha existente ${verbo} ${nombrarRoles(roles)}: no tienes permiso.`;
  });

  /** El rol de cliente se agrega con `crear`; cualquier otro, con `editar`. */
  private puedeAgregar(rol: RolDeTercero): boolean {
    const permiso = rol === 'cliente' ? PERMISOS_TER.crear : PERMISOS_TER.editar;
    return tienePermiso(this.sesion.permisos(), permiso);
  }

  protected cambiarModo(m: Modo | null): void {
    if (m) this.modo.set(m);
  }

  protected alternarRol(rol: RolDeTercero, activo: boolean): void {
    this.rolesElegidos.update((l) =>
      activo ? [...new Set([...l, rol])] : l.filter((x) => x !== rol),
    );
  }

  protected criterios(c: Coincidencia): string {
    const t: Record<string, string> = {
      identificadorFiscal: 'mismo identificador fiscal',
      telefono: 'mismo teléfono',
      nombre: 'nombre parecido',
    };
    return c.criterios.map((x) => t[x] ?? x).join(', ');
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.error.set(null);
    this.errorNombre.set(this.nombre().trim() ? null : 'Escribe el nombre.');
    if (this.errorNombre()) return;
    this.coincidencias.set([]);
    this.fiscalRepetido.set(false);
    this.ocupado.set(true);
    // §6.1: antes de guardar se buscan coincidencias; si hay, la persona decide.
    const fiscal = this.modo() === 'completa' ? sinVacio(this.identificadorFiscal()) : undefined;
    const d = await this.api.buscarDuplicados({
      nombre: this.nombre().trim(),
      identificadorFiscal: fiscal,
      telefono: sinVacio(this.telefono()),
    });
    this.ocupado.set(false);
    if (d.ok && d.valor.coincidencias.length > 0) {
      this.coincidencias.set(d.valor.coincidencias);
      this.fiscalRepetido.set(
        d.valor.coincidencias.some((c) => c.criterios.includes('identificadorFiscal')),
      );
      return;
    }
    await this.crear(false);
  }

  private cuerpo(confirma: boolean): DatosDeTerceroNuevo {
    const base = { nombre: this.nombre().trim(), telefono: sinVacio(this.telefono()) };
    if (this.modo() === 'rapida')
      return { ...base, ...(confirma ? { confirmaDistinto: true } : {}) };
    return {
      ...base,
      tipoPersona: this.tipoPersona(),
      nombreComercial: sinVacio(this.nombreComercial()),
      identificadorFiscal: sinVacio(this.identificadorFiscal()),
      clasificacionId: this.clasificacionId() ?? undefined,
      roles: this.rolesElegidos(),
      ...(confirma ? { confirmaDistinto: true } : {}),
    };
  }

  protected async crear(confirma: boolean): Promise<void> {
    if (this.ocupado()) return;
    this.ocupado.set(true);
    this.error.set(null);
    const cuerpo = this.cuerpo(confirma);
    const r = await this.intento.ejecutar(cuerpo, (k) => this.api.crearTercero(cuerpo, k));
    this.ocupado.set(false);
    if (r.ok) {
      this.notificaciones.mostrar('Tercero creado');
      this.ref.cerrar({ id: r.valor.id });
      return;
    }
    const e = r.error;
    if (
      e.codigo === 'ter.tercero.posible_duplicado' ||
      e.codigo === 'ter.tercero.identificador_fiscal_repetido'
    ) {
      const cuerpoError = e.cuerpo as
        | {
            coincidencias?: Coincidencia[];
            existente?: { id: string; nombre: string; roles: RolDeTercero[] };
          }
        | undefined;
      const lista: Coincidencia[] =
        cuerpoError?.coincidencias ??
        (cuerpoError?.existente
          ? [
              {
                tercero: {
                  id: cuerpoError.existente.id,
                  nombre: cuerpoError.existente.nombre,
                  identificadorFiscal: sinVacio(this.identificadorFiscal()) ?? null,
                  roles: cuerpoError.existente.roles,
                  estado: 'activo',
                },
                criterios: ['identificadorFiscal'],
              },
            ]
          : []);
      this.fiscalRepetido.set(e.codigo === 'ter.tercero.identificador_fiscal_repetido');
      this.coincidencias.set(lista);
      if (lista.length === 0) this.error.set(e);
      return;
    }
    this.error.set(e);
  }

  /** Usa la ficha existente: le agrega los roles pedidos que su permiso admite (§6.1) y abre su ficha. */
  protected async usarExistente(id: string): Promise<void> {
    if (this.ocupado()) return;
    this.ocupado.set(true);
    this.error.set(null);
    const t = await this.api.obtenerTercero(id);
    if (!t.ok) {
      this.ocupado.set(false);
      this.error.set(t.error);
      return;
    }
    let actual: Tercero = t.valor;
    const omitidos = this.rolesSinPermiso().filter((r) => !actual.roles.includes(r));
    for (const rol of this.modo() === 'completa' ? this.rolesElegidos() : []) {
      if (actual.roles.includes(rol) || !this.puedeAgregar(rol)) continue;
      const intento = new IntentoLogico();
      const r = await intento.ejecutar({ rol, version: actual.version }, (k) =>
        this.api.agregarRol(id, rol, actual.version, k),
      );
      if (!r.ok) {
        this.ocupado.set(false);
        this.error.set(r.error);
        return;
      }
      actual = r.valor;
    }
    if (omitidos.length > 0) {
      const ellos = omitidos.length === 1 ? 'agregarlo' : 'agregarlos';
      this.notificaciones.mostrar(
        `Tercero abierto sin ${nombrarRoles(omitidos)}: no tienes permiso para ${ellos}.`,
      );
    }
    this.ocupado.set(false);
    this.ref.cerrar({ id });
  }
}
