import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import {
  CrmServicio,
  type CambioDeSegmento,
  type CriteriosDeSegmento,
  type DatosDeSegmento,
  type ErrorDeApi,
  type ResultadoApi,
  type RolDeSegmento,
  type Segmento,
} from '@nucleo/crm';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import { tienePermiso } from '@nucleo/sesion/permisos';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { TercerosServicio, type ClasificacionDeTercero } from '@nucleo/terceros';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { operacionEnDialogo } from '@ui/superposicion/operacion-en-dialogo';
import { Segmentado } from '@ui/pesados';
import { confirmar } from '../administracion/compartido/confirmacion';
import { PREGUNTA_DE_DESCARTE } from '../inventarios/captura-sesion';
import { esFechaReal } from './fechas';
import { PERMISOS_CRM } from './permisos';
import { ETIQUETA_ROL, ROLES_DE_SEGMENTO, canonicoDeCriterios } from './segmento-etiquetas';

/** Datos del panel: sin `segmento` es un alta; con él, la ficha de cambio (lo último que se leyó de la lista). */
export interface DatosDeSegmentoFicha {
  readonly segmento?: Segmento;
}

export const MAXIMO_NOMBRE_DE_SEGMENTO = 120;
const CODIGO_VERSION_OBSOLETA = 'core.version_obsoleta';

type Unidades = 'cualquiera' | 'si' | 'no';
type Cuerpo = DatosDeSegmento | CambioDeSegmento;
type Envio = EnvioCongelado<Cuerpo, ResultadoApi<Segmento>>;

const OPCIONES_UNIDADES: readonly { valor: Unidades; etiqueta: string }[] = [
  { valor: 'cualquiera', etiqueta: 'Cualquiera' },
  { valor: 'si', etiqueta: 'Con unidades' },
  { valor: 'no', etiqueta: 'Sin unidades' },
];

const unidadesDe = (u: boolean | undefined): Unidades =>
  u === undefined ? 'cualquiera' : u ? 'si' : 'no';

/**
 * Alta y cambio de un segmento (SPEC-CRM-002 §6 punto 6; US-CRM-012). Criterios: clasificaciones activas, roles, con o
 * sin unidades y compras en un periodo (las dos fechas juntas). En el cambio se manda solo lo que cambió y la `version`;
 * un 409 no se reenvía: se relee y lo no tocado toma lo vigente. Respuesta perdida: el envío queda congelado y se repite
 * con la misma clave (L27). Sin permiso de administrar, la ficha solo muestra lo guardado.
 */
@Component({
  selector: 'app-segmento-ficha',
  imports: [Aviso, Boton, Campo, Segmentado],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (!puedeEscribir()) {
        <p class="ayuda" data-solo-lectura>Solo puede ver este segmento.</p>
      }
      @if (porConfirmar()) {
        <ui-aviso tono="advertencia" data-por-confirmar>
          No sabemos si el segmento se guardó: no llegó la respuesta. Repita el mismo envío; no se
          duplicará.
          <button uiBoton type="button" data-reintentar (click)="reintentar()">
            Repetir el envío
          </button>
        </ui-aviso>
      } @else if (aviso(); as a) {
        <ui-aviso tono="advertencia" data-conflicto>{{ a }}</ui-aviso>
      } @else if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }

      <ui-campo
        etiqueta="Nombre"
        [(valor)]="nombre"
        [error]="errorNombre()"
        [deshabilitado]="bloqueado() || !puedeEscribir()"
      />

      <fieldset class="grupo" [disabled]="bloqueado() || !puedeEscribir()">
        <legend>Clasificaciones</legend>
        @if (cargandoClasificaciones()) {
          <p class="ayuda" role="status">Cargando clasificaciones…</p>
        } @else if (errorClasificaciones(); as m) {
          <p class="ayuda" data-error-clasificaciones>{{ m }}</p>
        } @else if (opcionesClasificacion().length === 0) {
          <p class="ayuda">No hay clasificaciones activas. El criterio no filtra.</p>
        } @else {
          @for (c of opcionesClasificacion(); track c.id) {
            <label class="opcion">
              <input
                type="checkbox"
                [checked]="clasificaciones().includes(c.id)"
                (change)="alternarClasificacion(c.id, $event)"
              />
              {{ c.nombre }}
            </label>
          }
        }
      </fieldset>

      <fieldset class="grupo" [disabled]="bloqueado() || !puedeEscribir()">
        <legend>Roles</legend>
        @for (r of roles; track r) {
          <label class="opcion">
            <input
              type="checkbox"
              [checked]="rolesElegidos().includes(r)"
              (change)="alternarRol(r, $event)"
            />
            {{ etiquetaRol(r) }}
          </label>
        }
      </fieldset>

      <ui-segmentado
        etiqueta="Con unidades"
        [opciones]="opcionesUnidades"
        [valor]="unidades()"
        (valorChange)="cambiarUnidades($event)"
      />

      <fieldset class="grupo" [disabled]="bloqueado() || !puedeEscribir()">
        <legend>Compras en el periodo</legend>
        <label class="campo">
          <span>Desde (AAAA-MM-DD)</span>
          <input type="date" name="desde" [value]="desde()" (input)="desde.set(valorDe($event))" />
        </label>
        <label class="campo">
          <span>Hasta (AAAA-MM-DD)</span>
          <input type="date" name="hasta" [value]="hasta()" (input)="hasta.set(valorDe($event))" />
        </label>
        @if (errorCompras(); as m) {
          <p class="error" role="alert" data-error-compras>{{ m }}</p>
        }
      </fieldset>

      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.intentarCerrar()">
          Cancelar
        </button>
        @if (puedeEscribir()) {
          <button uiBoton type="submit" variante="primario" [disabled]="bloqueado()">
            Guardar
          </button>
        }
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SegmentoFicha {
  private readonly api = inject(CrmServicio);
  private readonly terceros = inject(TercerosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<Segmento>>(RefSuperposicion);
  private readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeSegmentoFicha;
  private base: Segmento | null = this.datos.segmento ?? null;
  protected readonly editando = this.base !== null;
  private readonly envio: Envio = new EnvioCongelado<Cuerpo, ResultadoApi<Segmento>>();
  protected readonly operacion = operacionEnDialogo(this.ref, {
    confirmarCierre: () =>
      confirmar(this.superposicion, {
        titulo: 'Segmento sin confirmar',
        mensaje:
          'El segmento pudo quedar guardado. Si cierra, revise la lista antes de capturarlo otra vez.',
        textoConfirmar: 'Cerrar sin confirmar',
      }),
    sinRespuesta: () => this.envio.porConfirmar(),
    alDescartar: () =>
      this.hayCambios() ? confirmar(this.superposicion, PREGUNTA_DE_DESCARTE) : true,
  });

  protected readonly porConfirmar = this.envio.porConfirmar;
  protected readonly bloqueado = computed(() => this.operacion.enVuelo() || this.porConfirmar());
  protected readonly puedeEscribir = computed(
    () =>
      this.sesion.permisosListos() &&
      tienePermiso(this.sesion.permisos(), PERMISOS_CRM.administrarOportunidades),
  );

  protected readonly roles = ROLES_DE_SEGMENTO;
  protected readonly opcionesUnidades = OPCIONES_UNIDADES;
  protected readonly nombre = signal(this.base?.nombre ?? '');
  protected readonly clasificaciones = signal<readonly string[]>(
    this.base?.criterios.clasificaciones ?? [],
  );
  protected readonly rolesElegidos = signal<readonly RolDeSegmento[]>(
    this.base?.criterios.roles ?? [],
  );
  protected readonly unidades = signal<Unidades>(unidadesDe(this.base?.criterios.conUnidades));
  protected readonly desde = signal(this.base?.criterios.compras?.desde ?? '');
  protected readonly hasta = signal(this.base?.criterios.compras?.hasta ?? '');
  protected readonly opcionesClasificacion = signal<readonly ClasificacionDeTercero[]>([]);
  protected readonly cargandoClasificaciones = signal(true);
  protected readonly errorClasificaciones = signal<string | null>(null);
  protected readonly errorNombre = signal<string | null>(null);
  protected readonly errorCompras = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly aviso = signal<string | null>(null);

  constructor() {
    void this.cargarClasificaciones();
  }

  protected etiquetaRol(r: RolDeSegmento): string {
    return ETIQUETA_ROL[r];
  }

  protected valorDe(evento: Event): string {
    return (evento.target as HTMLInputElement).value;
  }

  protected alternarClasificacion(id: string, evento: Event): void {
    const marcada = (evento.target as HTMLInputElement).checked;
    const actual = this.clasificaciones().filter((x) => x !== id);
    this.clasificaciones.set(marcada ? [...actual, id] : actual);
  }

  /** El control segmentado puede devolver `null`; sin opción elegida se queda como estaba. */
  protected cambiarUnidades(valor: Unidades | null): void {
    if (valor) this.unidades.set(valor);
  }

  protected alternarRol(rol: RolDeSegmento, evento: Event): void {
    const marcado = (evento.target as HTMLInputElement).checked;
    const actual = this.rolesElegidos().filter((x) => x !== rol);
    this.rolesElegidos.set(marcado ? [...actual, rol] : actual);
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.bloqueado() || !this.puedeEscribir()) return;
    this.error.set(null);
    this.aviso.set(null);
    if (this.editando && !this.hayCambios()) {
      this.ref.cerrar();
      return;
    }
    const cuerpo = this.validar();
    if (!cuerpo) return;
    await this.tras(() => this.envio.enviar(cuerpo, (k) => this.llamada(cuerpo, k)));
  }

  protected reintentar(): void {
    if (this.bloqueado()) return;
    void this.tras(() => this.envio.reintentar());
  }

  /** Tras la respuesta, en este orden: aviso si la persona ya cerró en vuelo; nada si la sesión terminó; si no, seguir. */
  private async tras(hacer: () => ReturnType<Envio['enviar']>): Promise<void> {
    const e = await this.operacion.enviar(hacer);
    if (!e) return;
    if (this.operacion.soltada() || this.ref.cerrada) {
      if (this.operacion.soltada() && e.destino === 'aplicado') {
        this.notificaciones.mostrar('El segmento que usted cerr� sí quedó guardado.');
      }
      return;
    }
    if (e.destino === 'por-confirmar') return;
    const r = e.resultado;
    if (r.ok) {
      this.ref.cerrar(r.valor);
      return;
    }
    if (r.error.codigo === CODIGO_VERSION_OBSOLETA && this.base) {
      await this.releerTrasConflicto();
      return;
    }
    this.error.set(r.error);
  }

  private llamada(cuerpo: Cuerpo, clave: string): Promise<ResultadoApi<Segmento>> {
    if (this.base) {
      return this.api.cambiarSegmento(this.base.id, cuerpo as CambioDeSegmento, clave);
    }
    return this.api.crearSegmento(cuerpo as DatosDeSegmento, clave);
  }

  /** Un 409 se resuelve leyendo: lo que la persona no tocó toma lo vigente; lo tocado se conserva. */
  private async releerTrasConflicto(): Promise<void> {
    const previo = this.base!;
    const leido = await this.api.obtenerSegmento(previo.id);
    if (this.ref.cerrada) return;
    if (!leido.ok) {
      this.error.set(leido.error);
      return;
    }
    if (this.nombre() === previo.nombre) this.nombre.set(leido.valor.nombre);
    if (canonicoDeCriterios(this.criteriosActuales()) === canonicoDeCriterios(previo.criterios)) {
      this.cargarCriterios(leido.valor.criterios);
    }
    this.base = leido.valor;
    this.aviso.set(
      'Otro cambio se guardó antes. Lo que usted no tocó ya es la versión vigente; revise y guarde otra vez.',
    );
  }

  private validar(): Cuerpo | null {
    this.errorNombre.set(null);
    this.errorCompras.set(null);
    const nombre = this.nombre().trim();
    if (nombre === '') this.errorNombre.set('Escriba el nombre del segmento.');
    else if (nombre.length > MAXIMO_NOMBRE_DE_SEGMENTO)
      this.errorNombre.set(`Admite hasta ${MAXIMO_NOMBRE_DE_SEGMENTO} caracteres.`);

    const d = this.desde();
    const h = this.hasta();
    if ((d === '') !== (h === '')) {
      this.errorCompras.set('Escriba las dos fechas del periodo de compras.');
    } else if (d !== '' && (!esFechaReal(d) || !esFechaReal(h))) {
      this.errorCompras.set('Las fechas van como AAAA-MM-DD.');
    } else if (d !== '' && d > h) {
      this.errorCompras.set('La fecha desde no puede ser posterior a hasta.');
    }
    if (this.errorNombre() || this.errorCompras()) return null;

    const criterios = this.criteriosActuales();
    if (!this.base) return { nombre, criterios };
    return {
      ...(nombre !== this.base.nombre ? { nombre } : {}),
      ...(canonicoDeCriterios(criterios) !== canonicoDeCriterios(this.base.criterios)
        ? { criterios }
        : {}),
      version: this.base.version,
    };
  }

  private criteriosActuales(): CriteriosDeSegmento {
    const u = this.unidades();
    const clas = this.clasificaciones();
    const roles = this.rolesElegidos();
    return {
      version: 1,
      ...(clas.length > 0 ? { clasificaciones: [...clas].sort() } : {}),
      ...(roles.length > 0 ? { roles: [...roles].sort() } : {}),
      ...(u === 'cualquiera' ? {} : { conUnidades: u === 'si' }),
      ...(this.desde() !== '' && this.hasta() !== ''
        ? { compras: { desde: this.desde(), hasta: this.hasta() } }
        : {}),
    };
  }

  private cargarCriterios(c: CriteriosDeSegmento): void {
    this.clasificaciones.set(c.clasificaciones ?? []);
    this.rolesElegidos.set(c.roles ?? []);
    this.unidades.set(unidadesDe(c.conUnidades));
    this.desde.set(c.compras?.desde ?? '');
    this.hasta.set(c.compras?.hasta ?? '');
  }

  /** Lo capturado frente a lo último leído (alta: cualquier dato escrito). */
  private hayCambios(): boolean {
    if (!this.base) {
      return (
        this.nombre().trim() !== '' ||
        this.clasificaciones().length > 0 ||
        this.rolesElegidos().length > 0 ||
        this.unidades() !== 'cualquiera' ||
        this.desde() !== '' ||
        this.hasta() !== ''
      );
    }
    return (
      this.nombre() !== this.base.nombre ||
      canonicoDeCriterios(this.criteriosActuales()) !== canonicoDeCriterios(this.base.criterios)
    );
  }

  /** Solo clasificaciones activas se ofrecen; las ya guardadas que ya no están activas se conservan en el criterio. */
  private async cargarClasificaciones(): Promise<void> {
    const r = await this.terceros.listarClasificaciones({ pagina: 1, tamano: 200 });
    this.cargandoClasificaciones.set(false);
    if (r.ok) {
      this.opcionesClasificacion.set(r.valor.datos.filter((c) => c.activa !== false));
    } else {
      this.errorClasificaciones.set(r.error.mensaje);
    }
  }
}
