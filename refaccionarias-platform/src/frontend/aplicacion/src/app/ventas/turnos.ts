import {
  ChangeDetectionStrategy,
  Component,
  TemplateRef,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { firstValueFrom } from 'rxjs';
import { formatearImporte } from '@nucleo/comun/importe';
import { IntentoLogico } from '@nucleo/idempotencia/idempotencia';
import { PosServicio } from '@nucleo/pos';
import type { ErrorDeApi, RespuestaDeCorte, Turno } from '@nucleo/pos';
import { Aviso, Boton, Insignia, NotificacionServicio, SuperposicionServicio } from '@ui';
import { Segmentado } from '@ui/pesados';
import { ListaInv } from '../inventarios/lista-inv';
import { mostrarFecha } from '../ter-cat/comun';
import { pedirMotivo } from '../ter-cat/motivo';
import { PERMISOS_VEN, cualquiera } from './permisos';
import { CorteDialogo, DatosDeCorteDialogo } from './turno-dialogos';

type Filtro = '' | 'abierto' | 'cerrado';
const ESTADOS: readonly { valor: Filtro; etiqueta: string }[] = [
  { valor: '', etiqueta: 'Todos' },
  { valor: 'abierto', etiqueta: 'Abiertos' },
  { valor: 'cerrado', etiqueta: 'Cerrados' },
];

/**
 * Turnos (IT-033; SPEC-POS-001 §5.1): el cajero ve solo los suyos; quien tiene `pos.corte.autorizar_diferencia` o consulta de
 * caja ve los de la sucursal. Reabrir un turno cerrado es de un autorizador: exige motivo, no pide 428 (DEC-131, punto 8) y
 * el corte anterior queda anulado, no borrado. Solo se reabre el último turno cerrado de la caja. Con el turno abierto no hay
 * esperado en ninguna columna.
 */
@Component({
  selector: 'app-turnos',
  imports: [Aviso, Boton, Insignia, ListaInv, Segmentado],
  template: `
    <app-lista-inv
      titulo="Turnos"
      etiquetaTabla="Turnos"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para consultar turnos"
      [revision]="estado()"
      tituloVacio="No hay turnos"
      descripcionVacio="Abre un turno en «Mi turno» para empezar a cobrar."
      elementos="turnos"
    >
      <div filtros class="herramientas">
        <ui-segmentado
          etiqueta="Estado del turno"
          [opciones]="estados"
          [valor]="estado()"
          (valorChange)="cambiarEstado($event)"
        />
      </div>
      @if (errorDeMiTurno(); as e) {
        <ui-aviso tono="advertencia" data-error-mi-turno>
          No se pudo saber cuál es tu turno, así que no se ofrece cerrar turnos de otros.
          {{ e.mensaje }}
          <button uiBoton type="button" data-reintentar-mi-turno (click)="cargarMiTurno()">
            Reintentar
          </button>
        </ui-aviso>
      }
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-reapertura>{{ e.mensaje }}</ui-aviso>
      }
    </app-lista-inv>
    <ng-template #celdaEstado let-t>
      <ui-insignia
        [tono]="t.estado === 'abierto' ? 'correcto' : 'neutra'"
        [texto]="t.estado === 'abierto' ? 'Abierto' : 'Cerrado'"
      />
    </ng-template>
    <ng-template #celdaAcciones let-t>
      @if (
        puedeCortarAjenos() &&
        miTurnoId() !== undefined &&
        t.estado === 'abierto' &&
        t.id !== miTurnoId()
      ) {
        <button
          tamano="compacto"
          uiBoton
          type="button"
          variante="fantasma"
          data-cortar-ajeno
          [attr.aria-label]="'Cerrar el turno de ' + t.cajero.nombre"
          [disabled]="ocupado()"
          (click)="cortarAjeno(t)"
        >
          Cerrar turno
        </button>
      }
      @if (puedeReabrir() && t.estado === 'cerrado') {
        <button
          tamano="compacto"
          uiBoton
          type="button"
          variante="fantasma"
          [attr.aria-label]="'Reabrir el turno de ' + t.cajero.nombre"
          [disabled]="ocupado()"
          (click)="reabrir(t)"
        >
          Reabrir
        </button>
      }
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Turnos {
  private readonly api = inject(PosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly lista = viewChild(ListaInv);
  private readonly celdaEstado = viewChild<TemplateRef<{ $implicit: Turno }>>('celdaEstado');
  private readonly celdaAcciones = viewChild<TemplateRef<{ $implicit: Turno }>>('celdaAcciones');
  protected readonly estados = ESTADOS;
  protected readonly estado = signal<Filtro>('');
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly puedeVer = computed(() =>
    cualquiera(
      PERMISOS_VEN.abrirTurno,
      PERMISOS_VEN.corte,
      PERMISOS_VEN.autorizarDiferencia,
      PERMISOS_VEN.consultarCaja,
      PERMISOS_VEN.reabrir,
    )(this.sesion.permisos()),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  /** Cerrar el turno de otra persona exige los dos permisos de cierre (DEC-149); sin ellos el servidor responde 404. */
  protected readonly puedeCortarAjenos = computed(
    () =>
      tienePermiso(this.sesion.permisos(), PERMISOS_VEN.corte) &&
      tienePermiso(this.sesion.permisos(), PERMISOS_VEN.autorizarDiferencia),
  );
  /**
   * El turno propio de quien mira, para no ofrecer como «ajeno» el suyo: ese se cierra en «Mi turno». `undefined`: todavía no
   * se sabe (o no se pudo leer).
   */
  protected readonly miTurnoId = signal<string | null | undefined>(undefined);
  protected readonly errorDeMiTurno = signal<ErrorDeApi | null>(null);
  protected readonly puedeReabrir = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_VEN.reabrir),
  );

  protected readonly columnas = computed(() => [
    {
      clave: 'caja',
      encabezado: 'Caja',
      valor: (t: Turno) => `${t.caja.clave} · ${t.caja.nombre}`,
    },
    { clave: 'cajero', encabezado: 'Cajero', valor: (t: Turno) => t.cajero.nombre },
    { clave: 'abierto', encabezado: 'Abierto', valor: (t: Turno) => mostrarFecha(t.abiertoEn) },
    { clave: 'cerrado', encabezado: 'Cerrado', valor: (t: Turno) => mostrarFecha(t.cerradoEn) },
    {
      clave: 'fondo',
      encabezado: 'Fondo',
      tipo: 'cifra' as const,
      valor: (t: Turno) => formatearImporte(t.fondoInicial),
    },
    {
      clave: 'reaperturas',
      encabezado: 'Reaperturas',
      tipo: 'cifra' as const,
      valor: (t: Turno) => String(t.reaperturas),
    },
    { clave: 'estado', encabezado: 'Estado', plantilla: this.celdaEstado() },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaAcciones() },
  ]);
  protected readonly claveFila = (t: Turno) => t.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarTurnos({ ...p, estado: this.estado() || null });

  constructor() {
    void this.cargarMiTurno();
  }

  protected async cargarMiTurno(): Promise<void> {
    this.errorDeMiTurno.set(null);
    const r = await this.api.turnoActual();
    this.miTurnoId.set(r.ok ? (r.valor?.id ?? null) : undefined);
    if (!r.ok) this.errorDeMiTurno.set(r.error);
  }

  protected async cortarAjeno(t: Turno): Promise<void> {
    if (!this.puedeCortarAjenos() || this.ocupado()) return;
    let dudoso = false;
    const ref = this.superposicion.abrirDialogo<RespuestaDeCorte, DatosDeCorteDialogo>(
      CorteDialogo,
      {
        titulo: `Cerrar el turno de ${t.cajero.nombre}`,
        datos: { turno: t, ajeno: true, alQuedarEnDuda: () => (dudoso = true) },
        ancho: 'amplio',
      },
    );
    const r = await firstValueFrom(ref.cerrado);
    if (r || dudoso) this.lista()?.recargar();
  }

  protected cambiarEstado(v: Filtro | null): void {
    if (v !== null) this.estado.set(v);
  }

  /**
   * La respuesta de una reapertura se puede perder (y el reintento chocar por versión) aunque el servidor sí la aplicó: se
   * vuelve a leer el turno antes de decir que falló.
   */
  private async yaQuedoReabierto(t: Turno, e: ErrorDeApi): Promise<boolean> {
    if (e.clase !== 'sin-red' && e.clase !== 'servidor' && e.clase !== 'version') return false;
    const r = await this.api.obtenerTurno(t.id);
    return r.ok && r.valor.estado === 'abierto' && r.valor.reaperturas > t.reaperturas;
  }

  protected async reabrir(t: Turno): Promise<void> {
    if (!this.puedeReabrir() || this.ocupado()) return;
    const motivo = await pedirMotivo(this.superposicion, {
      titulo: 'Reabrir turno',
      mensaje:
        'El corte anterior queda anulado (no se borra) y habrá que hacer uno nuevo. El motivo queda en la bitácora.',
      textoConfirmar: 'Reabrir turno',
      obligatorio: true,
    });
    if (!motivo) return;
    this.error.set(null);
    this.ocupado.set(true);
    const cuerpo = { motivo, version: t.version };
    const r = await new IntentoLogico().ejecutar(cuerpo, (k) =>
      this.api.reabrirTurno(t.id, cuerpo, k),
    );
    if (!r.ok && (await this.yaQuedoReabierto(t, r.error))) {
      this.ocupado.set(false);
      this.notificaciones.mostrar('El turno ya quedó reabierto');
      this.lista()?.recargar();
      return;
    }
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      if (r.error.clase === 'version') this.lista()?.recargar();
      return;
    }
    this.notificaciones.mostrar('Turno reabierto');
    this.lista()?.recargar();
  }
}
