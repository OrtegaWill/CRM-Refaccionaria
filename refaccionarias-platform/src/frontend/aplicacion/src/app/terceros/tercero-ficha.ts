import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ENTORNO, IntentoLogico, SesionServicio, moduloAdmitido, tienePermiso } from '@nucleo';
import type { ClasificacionDeTercero, ErrorDeApi, RolDeTercero, Tercero } from '@nucleo/terceros';
import { TercerosServicio } from '@nucleo/terceros';
import { Aviso, Boton, Insignia, NotificacionServicio, SuperposicionServicio } from '@ui';
import { Pestana, Pestanas } from '@ui/pesados';
import { confirmar } from '../administracion/compartido/confirmacion';
import { PERMISOS_TER } from '../ter-cat/permisos';
import { pedirMotivo } from '../ter-cat/motivo';
import { puedeLeerCrm } from '../crm/permisos';
import { SeguimientoDelTercero } from '../crm/seguimiento-del-tercero';
import { ArchivosDeEntidad } from '../archivos/archivos-de-entidad';
import { PERMISOS_FIS } from '../fiscal/permisos';
import { DatosDeFormularioDeReceptor, FormularioDeReceptor } from '../fiscal/receptor-formulario';
import { FichaCondiciones } from './ficha-condiciones';
import { FichaContactos } from './ficha-contactos';
import { FichaDuplicados } from './ficha-duplicados';
import { FichaDirecciones } from './ficha-direcciones';
import { FichaHistorial } from './ficha-historial';
import { DatosDeEdicionDeTercero, TerceroEdicion } from './tercero-edicion';
import { ROLES } from './tercero-formulario';

/**
 * Ficha de un tercero (IT-024; SPEC-TER-001 §5.1): datos, contactos, direcciones, condiciones (solo con
 * `ter.tercero.condiciones`) e historial en pestañas. Las acciones sensibles piden permiso y motivo: inactivar,
 * reactivar, bloquear (ventas y compras por separado, con `false` se desbloquea), agregar y quitar roles (el de
 * cliente se agrega con `ter.tercero.crear`; DEC-219 H-28 A). El
 * público en general no se inactiva ni se bloquea (BR-TER-005): el servidor lo rechaza y aquí no se ofrece.
 */
@Component({
  selector: 'app-tercero-ficha',
  imports: [
    ArchivosDeEntidad,
    FichaDuplicados,
    Aviso,
    Boton,
    FichaCondiciones,
    FichaContactos,
    FichaDirecciones,
    FichaHistorial,
    Insignia,
    Pestanas,
    RouterLink,
    SeguimientoDelTercero,
  ],
  template: `
    <section class="pagina" aria-labelledby="titulo-ficha">
      <a routerLink="/clientes/terceros" data-volver>Volver a terceros</a>
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          <button uiBoton type="button" (click)="cargar()">Reintentar</button>
        </ui-aviso>
      }
      @if (tercero(); as t) {
        <header class="ficha-cabecera">
          <h2 id="titulo-ficha">{{ t.nombre }}</h2>
          <span class="insignias">
            @for (r of t.roles; track r) {
              <ui-insignia tono="informacion" [texto]="etiquetaRol(r)" />
            }
            @if (t.estado === 'inactivo') {
              <ui-insignia tono="neutra" texto="Inactivo" />
            }
            @if (t.bloqueadoVentas) {
              <ui-insignia tono="peligro" texto="Bloqueado para ventas" />
            }
            @if (t.bloqueadoCompras) {
              <ui-insignia tono="peligro" texto="Bloqueado para compras" />
            }
            @if (t.incompleto) {
              <ui-insignia tono="advertencia" texto="Incompleto" />
            }
            @if (t.esPublicoGeneral) {
              <ui-insignia tono="neutra" texto="Público en general" />
            }
          </span>
        </header>

        <div class="acciones">
          @if (puedeEditar()) {
            <button uiBoton type="button" data-editar (click)="editar(t)">Editar datos</button>
          }
          @for (r of rolesPorAgregar(t); track r.valor) {
            <button
              uiBoton
              type="button"
              variante="fantasma"
              [attr.data-agregar-rol]="r.valor"
              [disabled]="ocupado()"
              (click)="agregarRol(t, r.valor)"
            >
              Agregar rol {{ r.etiqueta.toLowerCase() }}
            </button>
          }
          @if (puedeEditar()) {
            @if (t.roles.length > 1 && !t.esPublicoGeneral) {
              @for (r of t.roles; track r) {
                <button
                  uiBoton
                  type="button"
                  variante="fantasma"
                  [attr.data-quitar-rol]="r"
                  [disabled]="ocupado()"
                  (click)="quitarRol(t, r)"
                >
                  Quitar rol {{ etiquetaRol(r).toLowerCase() }}
                </button>
              }
            }
          }
          @if (puedeDatosFiscales() && t.roles.includes('cliente') && !t.esPublicoGeneral) {
            <button
              uiBoton
              type="button"
              variante="fantasma"
              data-datos-fiscales
              (click)="datosFiscales(t)"
            >
              Datos fiscales
            </button>
          }
          @if (!t.esPublicoGeneral) {
            @if (puedeInactivar()) {
              @if (t.estado === 'activo') {
                <button
                  uiBoton
                  type="button"
                  variante="destructivo"
                  data-inactivar
                  [disabled]="ocupado()"
                  (click)="inactivar(t)"
                >
                  Inactivar
                </button>
              } @else {
                <button
                  uiBoton
                  type="button"
                  data-reactivar
                  [disabled]="ocupado()"
                  (click)="reactivar(t)"
                >
                  Reactivar
                </button>
              }
            }
            @if (puedeBloquear()) {
              <button
                uiBoton
                type="button"
                variante="fantasma"
                data-bloquear
                [disabled]="ocupado()"
                (click)="bloquear(t)"
              >
                {{ t.bloqueadoVentas || t.bloqueadoCompras ? 'Cambiar bloqueo' : 'Bloquear' }}
              </button>
            }
          }
        </div>

        <ui-pestanas etiqueta="Secciones de la ficha" [pestanas]="pestanas()" [(activa)]="pestana">
          @switch (pestana()) {
            @case ('datos') {
              <dl class="region-pestana datos" data-datos>
                <dt>Tipo de persona</dt>
                <dd>{{ t.tipoPersona === 'fisica' ? 'Persona física' : 'Persona moral' }}</dd>
                @if (t.claveExterna) {
                  <dt>Clave externa</dt>
                  <dd data-clave-externa>{{ t.claveExterna }}</dd>
                }
                <dt>Nombre comercial</dt>
                <dd>{{ t.nombreComercial || '—' }}</dd>
                <dt>Identificador fiscal</dt>
                <dd>{{ t.identificadorFiscal || '—' }}</dd>
                <dt>Clasificación</dt>
                <dd>{{ nombreClasificacion(t.clasificacionId) }}</dd>
                <dt>Contacto principal</dt>
                <dd>
                  {{ t.contactoPrincipal ? t.contactoPrincipal.nombre : '—' }}
                  @if (t.contactoPrincipal?.telefono) {
                    · {{ t.contactoPrincipal?.telefono }}
                  }
                </dd>
              </dl>
            }
            @case ('contactos') {
              <app-ficha-contactos [terceroId]="t.id" [puedeEditar]="puedeEditarContactos()" />
            }
            @case ('direcciones') {
              <app-ficha-direcciones [terceroId]="t.id" [puedeEditar]="puedeEditarContactos()" />
            }
            @case ('condiciones') {
              <app-ficha-condiciones [terceroId]="t.id" [puedeEditar]="puedeCondiciones()" />
            }
            @case ('documentos') {
              <app-archivos-de-entidad
                [entidad]="entidadDeDocumentos"
                [entidadId]="t.id"
                titulo="Documentos del tercero"
                textoVacio="Todavía no hay documentos de este tercero."
                etiquetaCarga="Documento"
                [puedeSubir]="true"
              />
            }
            @case ('historial') {
              <app-ficha-historial [terceroId]="t.id" />
            }
            @case ('duplicados') {
              <app-ficha-duplicados [terceroId]="t.id" />
            }
            @case ('seguimiento') {
              <app-seguimiento-del-tercero [terceroId]="t.id" [terceroNombre]="t.nombre" />
            }
          }
        </ui-pestanas>
      }
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TerceroFicha {
  private readonly api = inject(TercerosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly ruta = inject(ActivatedRoute);
  /** El `:id` de la ruta; cambia si se navega de una ficha a otra. */
  protected readonly id = signal(this.ruta.snapshot.paramMap.get('id') ?? '');

  /** Entidad con la que TER vincula los documentos de un tercero en `/core/archivos`. */
  protected readonly entidadDeDocumentos = 'ter_tercero';
  protected readonly tercero = signal<Tercero | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly pestana = signal<string | null>('datos');
  private clasificaciones: readonly ClasificacionDeTercero[] = [];

  protected readonly puedeEditar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_TER.editar),
  );
  /** H-29: contactos y direcciones se escriben con el permiso limitado o con el completo. */
  protected readonly puedeEditarContactos = computed(
    () =>
      tienePermiso(this.sesion.permisos(), PERMISOS_TER.editarContacto) ||
      tienePermiso(this.sesion.permisos(), PERMISOS_TER.editar),
  );
  protected readonly puedeCondiciones = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_TER.condiciones),
  );
  protected readonly puedeInactivar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_TER.inactivar),
  );
  protected readonly puedeBloquear = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_TER.bloquear),
  );
  private readonly fisEncendido = inject(ENTORNO).banderas?.fis === true;
  /** Datos fiscales del receptor: sin la bandera `fis`, sin permiso o con el módulo no admitido en esta PC, no se ofrecen. */
  protected readonly puedeDatosFiscales = computed(
    () =>
      this.fisEncendido &&
      tienePermiso(this.sesion.permisos(), PERMISOS_FIS.emitir) &&
      moduloAdmitido(this.sesion.modulosDeLaPc(), 'fis'),
  );
  private readonly crmEncendido = inject(ENTORNO).banderas?.crm === true;
  /** IT-061: sin la bandera `crm`, sin permiso de CRM o con el módulo no admitido en esta PC, la pestaña no existe. */
  protected readonly puedeSeguimiento = computed(
    () =>
      this.crmEncendido &&
      puedeLeerCrm(this.sesion.permisos()) &&
      moduloAdmitido(this.sesion.modulosDeLaPc(), 'crm'),
  );
  /** IT-637: posibles duplicados exige `ter.tercero.crear` y no aplica al público en general (DEC-265 D1). */
  protected readonly puedeDuplicados = computed(
    () =>
      tienePermiso(this.sesion.permisos(), PERMISOS_TER.crear) && !this.tercero()?.esPublicoGeneral,
  );
  protected readonly pestanas = computed<Pestana[]>(() => [
    { clave: 'datos', etiqueta: 'Datos' },
    { clave: 'contactos', etiqueta: 'Contactos' },
    { clave: 'direcciones', etiqueta: 'Direcciones' },
    // Sin `ter.tercero.condiciones` la pestaña no existe: el servidor responde 403 a esa ruta.
    ...(this.puedeCondiciones() ? [{ clave: 'condiciones', etiqueta: 'Condiciones' }] : []),
    // Llevan datos personales: ver y subir exigen `ter.tercero.editar` (SPEC-CORE-002 §5.1, DEC-125).
    ...(this.puedeEditar() ? [{ clave: 'documentos', etiqueta: 'Documentos' }] : []),
    { clave: 'historial', etiqueta: 'Historial' },
    ...(this.puedeDuplicados() ? [{ clave: 'duplicados', etiqueta: 'Duplicados' }] : []),
    ...(this.puedeSeguimiento() ? [{ clave: 'seguimiento', etiqueta: 'Seguimiento' }] : []),
  ]);

  constructor() {
    const suscripcion = this.ruta.paramMap.subscribe((p) => this.id.set(p.get('id') ?? ''));
    inject(DestroyRef).onDestroy(() => suscripcion.unsubscribe());
    effect(() => {
      this.id();
      untracked(() => void this.cargar());
    });
  }

  protected etiquetaRol(r: RolDeTercero): string {
    return ROLES.find((x) => x.valor === r)?.etiqueta ?? r;
  }

  /** Los roles que le faltan y que el permiso de la persona admite agregar. */
  protected rolesPorAgregar(t: Tercero) {
    if (t.esPublicoGeneral) return [];
    const permisos = this.sesion.permisos();
    // DEC-219 H-28 A: el de cliente se agrega con `crear`; cualquier otro, con `editar`.
    return ROLES.filter(
      (r) =>
        !t.roles.includes(r.valor) &&
        tienePermiso(permisos, r.valor === 'cliente' ? PERMISOS_TER.crear : PERMISOS_TER.editar),
    );
  }

  protected nombreClasificacion(id: string | null): string {
    return this.clasificaciones.find((c) => c.id === id)?.nombre ?? (id ? id : '—');
  }

  protected async cargar(): Promise<void> {
    this.error.set(null);
    const [t, c] = await Promise.all([
      this.api.obtenerTercero(this.id()),
      this.api.listarClasificaciones(),
    ]);
    if (c.ok) this.clasificaciones = c.valor.datos;
    if (t.ok) this.tercero.set(t.valor);
    else {
      this.tercero.set(null);
      this.error.set(t.error);
    }
  }

  protected async editar(t: Tercero): Promise<void> {
    const ref = this.superposicion.abrirPanel<Tercero, DatosDeEdicionDeTercero>(TerceroEdicion, {
      titulo: `Editar a ${t.nombre}`,
      datos: { tercero: t, clasificaciones: this.clasificaciones },
    });
    const r = await firstValueFrom(ref.cerrado);
    if (r) this.tercero.set(r);
  }

  protected datosFiscales(t: Tercero): void {
    this.superposicion.abrirPanel<boolean, DatosDeFormularioDeReceptor>(FormularioDeReceptor, {
      titulo: 'Datos fiscales del cliente',
      datos: { terceroId: t.id, cliente: t.nombre },
    });
  }

  /** Corre una acción del servidor sobre el tercero y aplica su respuesta. */
  private async accion(
    cuerpo: unknown,
    llamada: (clave: string) => ReturnType<TercerosServicio['inactivar']>,
    exito: string,
  ): Promise<void> {
    this.ocupado.set(true);
    this.error.set(null);
    const r = await new IntentoLogico().ejecutar(cuerpo, llamada);
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.tercero.set(r.valor);
    this.notificaciones.mostrar(exito);
  }

  protected agregarRol(t: Tercero, rol: RolDeTercero): Promise<void> {
    return this.accion(
      { rol, version: t.version },
      (k) => this.api.agregarRol(t.id, rol, t.version, k),
      'Rol agregado',
    );
  }

  protected async quitarRol(t: Tercero, rol: RolDeTercero): Promise<void> {
    const si = await confirmar(this.superposicion, {
      titulo: 'Quitar rol',
      mensaje: `¿Quitar el rol de ${this.etiquetaRol(rol).toLowerCase()} a ${t.nombre}? Queda en bitácora.`,
      textoConfirmar: 'Quitar rol',
      destructiva: true,
    });
    if (!si) return;
    await this.accion(
      { rol, version: t.version },
      (k) => this.api.quitarRol(t.id, rol, t.version, k),
      'Rol quitado',
    );
  }

  protected async inactivar(t: Tercero): Promise<void> {
    const motivo = await pedirMotivo(this.superposicion, {
      titulo: 'Inactivar tercero',
      mensaje: `${t.nombre} dejará de admitir operaciones nuevas. Se conserva su historial.`,
      textoConfirmar: 'Inactivar',
      obligatorio: true,
      destructiva: true,
    });
    if (motivo === null) return;
    await this.accion(
      { motivo, version: t.version },
      (k) => this.api.inactivar(t.id, motivo, t.version, k),
      'Tercero inactivado',
    );
  }

  protected async reactivar(t: Tercero): Promise<void> {
    const si = await confirmar(this.superposicion, {
      titulo: 'Reactivar tercero',
      mensaje: `¿Reactivar a ${t.nombre}? Vuelve a admitir operaciones. Queda en bitácora.`,
      textoConfirmar: 'Reactivar',
    });
    if (!si) return;
    await this.accion(
      { version: t.version },
      (k) => this.api.reactivar(t.id, t.version, k),
      'Tercero reactivado',
    );
  }

  /** Alterna el bloqueo: si hay alguno, lo levanta; si no, bloquea ventas y compras. Pide motivo. */
  protected async bloquear(t: Tercero): Promise<void> {
    const hayBloqueo = t.bloqueadoVentas || t.bloqueadoCompras;
    const motivo = await pedirMotivo(this.superposicion, {
      titulo: hayBloqueo ? 'Desbloquear tercero' : 'Bloquear tercero',
      mensaje: hayBloqueo
        ? 'Se levantan los bloqueos de ventas y de compras.'
        : 'Se bloquean las ventas y las compras a su nombre. VEN rechaza la operación con este motivo.',
      textoConfirmar: hayBloqueo ? 'Desbloquear' : 'Bloquear',
      obligatorio: true,
      destructiva: !hayBloqueo,
    });
    if (motivo === null) return;
    const cuerpo = {
      bloqueadoVentas: !hayBloqueo,
      bloqueadoCompras: !hayBloqueo,
      motivo,
      version: t.version,
    };
    await this.accion(
      cuerpo,
      (k) => this.api.bloquear(t.id, cuerpo, k),
      hayBloqueo ? 'Tercero desbloqueado' : 'Tercero bloqueado',
    );
  }
}
