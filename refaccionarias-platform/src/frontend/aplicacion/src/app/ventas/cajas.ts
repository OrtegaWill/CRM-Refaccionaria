import {
  ChangeDetectionStrategy,
  Component,
  TemplateRef,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { SesionServicio, tienePermiso } from '@nucleo';
import { IntentoLogico } from '@nucleo/idempotencia/idempotencia';
import { PosServicio } from '@nucleo/pos';
import type { CambioDeCaja, Caja, DatosDeCajaNueva, ErrorDeApi } from '@nucleo/pos';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  Insignia,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { ListaInv } from '../inventarios/lista-inv';
import { guardarCierreDelPanel } from '../inventarios/captura-sesion';
import { PERMISOS_VEN } from './permisos';

/**
 * Alta y cambio de una caja (SPEC-POS-001 §5.1; `core.sucursal.administrar`). La `clave` no se edita. Una caja no se borra: se
 * desactiva, y con un turno abierto no se desactiva ni cambia de PC. El `PUT` manda solo lo que cambió y `version`.
 * Las cajas reales del negocio las da el negocio: no se siembra ninguna.
 */
@Component({
  selector: 'app-caja-formulario',
  imports: [Aviso, Boton, Campo],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-caja>{{ e.mensaje }}</ui-aviso>
      }
      <ui-campo
        etiqueta="Clave"
        [(valor)]="clave"
        [deshabilitado]="!!caja"
        [error]="errores()['clave'] ?? null"
      />
      <ui-campo etiqueta="Nombre" [(valor)]="nombre" [error]="errores()['nombre'] ?? null" />
      <ui-campo etiqueta="PC asignada (identificador, opcional)" [(valor)]="dispositivo" />
      @if (caja) {
        <label class="casilla-fila">
          <input
            class="casilla"
            type="checkbox"
            data-activa
            [checked]="activa()"
            (change)="activa.set($any($event.target).checked)"
          />
          Activa
        </label>
      }
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.intentarCerrar()">
          Cancelar
        </button>
        <button
          uiBoton
          type="submit"
          variante="primario"
          data-guardar-caja
          [disabled]="guardando()"
        >
          Guardar
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CajaFormulario {
  private readonly datos = (inject(DATOS_SUPERPOSICION) as { caja?: Caja } | undefined) ?? {};
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly api = inject(PosServicio);
  protected readonly caja = this.datos.caja;
  protected readonly clave = signal(this.caja?.clave ?? '');
  protected readonly nombre = signal(this.caja?.nombre ?? '');
  protected readonly dispositivo = signal(this.caja?.dispositivoId ?? '');
  protected readonly activa = signal(this.caja?.activa ?? true);
  protected readonly errores = signal<Readonly<Record<string, string>>>({});
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly guardando = signal(false);
  private readonly intento = new IntentoLogico();

  constructor() {
    guardarCierreDelPanel(
      this.ref,
      () => !this.caja && (this.clave().trim() !== '' || this.nombre().trim() !== ''),
    );
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.guardando()) return;
    const e: Record<string, string> = {};
    if (!this.clave().trim()) e['clave'] = 'Escribe la clave de la caja.';
    if (!this.nombre().trim()) e['nombre'] = 'Escribe el nombre de la caja.';
    this.errores.set(e);
    if (Object.keys(e).length) return;
    this.guardando.set(true);
    this.error.set(null);
    const r = this.caja ? await this.editar(this.caja) : await this.crear();
    this.guardando.set(false);
    if (r.ok) this.ref.cerrar(true);
    else this.error.set(r.error);
  }

  private crear() {
    const cuerpo: DatosDeCajaNueva = {
      clave: this.clave().trim(),
      nombre: this.nombre().trim(),
      ...(this.dispositivo().trim() ? { dispositivoId: this.dispositivo().trim() } : {}),
    };
    return this.intento.ejecutar(cuerpo, (k) => this.api.crearCaja(cuerpo, k));
  }

  private editar(c: Caja) {
    const cambios: Record<string, unknown> = {};
    if (this.nombre().trim() !== c.nombre) cambios['nombre'] = this.nombre().trim();
    if ((this.dispositivo().trim() || null) !== (c.dispositivoId ?? null))
      cambios['dispositivoId'] = this.dispositivo().trim() || null;
    if (this.activa() !== c.activa) cambios['activa'] = this.activa();
    const cuerpo = { ...cambios, version: c.version } as CambioDeCaja;
    return this.intento.ejecutar(cuerpo, (k) => this.api.editarCaja(c.id, cuerpo, k));
  }
}

/** Cajas de la sucursal (IT-033). */
@Component({
  selector: 'app-cajas',
  imports: [Boton, Insignia, ListaInv],
  template: `
    <app-lista-inv
      titulo="Cajas"
      etiquetaTabla="Cajas"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeAdministrar()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para administrar las cajas"
      tituloVacio="No hay cajas configuradas"
      descripcionVacio="Da de alta la primera caja de la sucursal para poder abrir turnos."
      elementos="cajas"
      (activar)="editar($event)"
    >
      <div encabezado>
        <button uiBoton type="button" variante="primario" data-nueva-caja (click)="crear()">
          Nueva caja
        </button>
      </div>
    </app-lista-inv>
    <ng-template #celdaAcciones let-c>
      <button
        tamano="compacto"
        uiBoton
        type="button"
        variante="fantasma"
        [attr.aria-label]="'Editar caja ' + c.clave"
        (click)="editar(c)"
      >
        Editar
      </button>
    </ng-template>
    <ng-template #celdaEstado let-c>
      <ui-insignia
        [tono]="c.activa ? 'correcto' : 'neutra'"
        [texto]="c.activa ? 'Activa' : 'Inactiva'"
      />
      @if (c.turnoAbierto) {
        <ui-insignia tono="informacion" texto="Con turno abierto" />
      }
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Cajas {
  private readonly api = inject(PosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly lista = viewChild(ListaInv);
  private readonly celdaAcciones = viewChild<TemplateRef<{ $implicit: Caja }>>('celdaAcciones');
  private readonly celdaEstado = viewChild<TemplateRef<{ $implicit: Caja }>>('celdaEstado');
  protected readonly puedeAdministrar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_VEN.cajas),
  );
  protected readonly sinPermiso = computed(
    () => this.sesion.permisosListos() && !this.puedeAdministrar(),
  );

  protected readonly columnas = computed(() => [
    { clave: 'clave', encabezado: 'Clave', valor: (c: Caja) => c.clave },
    { clave: 'nombre', encabezado: 'Nombre', peso: 2, valor: (c: Caja) => c.nombre },
    {
      clave: 'pc',
      encabezado: 'PC asignada',
      valor: (c: Caja) => c.dispositivoId ?? 'Sin asignar',
    },
    // Diseño 2026-12: «Activa» y «Con turno abierto» caben completos.
    { clave: 'estado', encabezado: 'Estado', peso: 2, minimo: 5, plantilla: this.celdaEstado() },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaAcciones() },
  ]);
  protected readonly claveFila = (c: Caja) => c.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) => this.api.listarCajas(p);

  protected async crear(): Promise<void> {
    const ref = this.superposicion.abrirPanel<boolean>(CajaFormulario, { titulo: 'Nueva caja' });
    if (await firstValueFrom(ref.cerrado)) this.lista()?.recargar();
  }

  protected async editar(c: Caja): Promise<void> {
    const ref = this.superposicion.abrirPanel<boolean, { caja: Caja }>(CajaFormulario, {
      titulo: `Caja ${c.clave}`,
      datos: { caja: c },
    });
    if (await firstValueFrom(ref.cerrado)) this.lista()?.recargar();
  }
}
