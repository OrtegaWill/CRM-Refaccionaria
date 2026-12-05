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
import { ENTORNO, SesionServicio, tienePermiso } from '@nucleo';
import { FinanzasServicio } from '@nucleo/finanzas';
import { cobrosPendientesDe } from '@nucleo/pos';
import type { Abono } from '@nucleo/finanzas';
import { Aviso, Boton, Insignia, SuperposicionServicio } from '@ui';
import { ColumnaTabla } from '@ui/pesados';
import { SelectorTercero } from '../compras/selector-tercero';
import { ListaInv } from '../inventarios/lista-inv';
import { mostrarFecha } from '../ter-cat/comun';
import { abrirComprobante } from '../ventas/comprobante';
import { AbonoFormulario } from './abono-formulario';
import { importeFin } from './comun-fin';
import { PERMISOS_FIN } from './permisos';
import { ReversaAbono, esEntradaDeReversa } from './reversa-abono';

/**
 * Abonos (IT-038; SPEC-FIN-001 §5.1, FR-FIN-004, BR-FIN-003). Se registra un abono (el dinero entra por caja) y se revierte
 * uno registrado por error, con autorización. Un abono no se edita ni se borra: se revierte completo y se vuelve a capturar.
 * Registrar y revertir mueven dinero de caja, así que piden también `pos.cobro.registrar`. Reimprimir un comprobante anterior
 * (IT-106; FR-POS-005) lo pide también, con la caja encendida (`venPos`): siempre sale como copia.
 *
 * Al volver a la lista (IT-285) se avisa si quien atiende dejó un abono o una reversa sin confirmar: se resuelve abriendo
 * «Registrar abono» o «Revertir» de ese abono, que consultan antes de dejar mandar otro.
 */
@Component({
  selector: 'app-abonos',
  imports: [Aviso, Boton, Insignia, ListaInv, SelectorTercero],
  template: `
    <app-lista-inv
      titulo="Abonos"
      etiquetaTabla="Abonos"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para ver abonos"
      [revision]="clienteId() ?? ''"
      tituloVacio="No hay abonos con ese filtro"
      descripcionVacio="Un abono entra por caja, en tu turno, y se aplica a lo que el cliente debe."
      elementos="abonos"
    >
      @if (puedeCobrar()) {
        <button encabezado uiBoton type="button" variante="primario" data-nuevo (click)="nuevo()">
          Registrar abono
        </button>
      }
      @if (puedeCobrar() && enDuda(); as d) {
        <ui-aviso filtros tono="advertencia" titulo="Envío sin confirmar" data-en-duda>
          @if (d.abonos > 0) {
            <span data-abono-en-duda>
              Hay un abono del que no se sabe si quedó registrado. Abre «Registrar abono» para
              consultarlo antes de cobrar otro.
            </span>
          }
          @if (d.reversas > 0) {
            <span data-reversa-en-duda>
              Hay una reversa de abono de la que no se sabe si quedó registrada. Abre «Revertir» en
              ese abono para consultarla antes de repetirla.
            </span>
          }
        </ui-aviso>
      }
      <div filtros class="herramientas">
        <app-selector-tercero etiqueta="Cliente" rol="cliente" [(valor)]="clienteId" />
      </div>
    </app-lista-inv>
    <ng-template #celdaEstado let-a>
      <ui-insignia
        [tono]="a.estado === 'vigente' ? 'correcto' : 'neutra'"
        [texto]="a.estado === 'vigente' ? 'Vigente' : 'Revertido'"
      />
    </ng-template>
    <ng-template #celdaAcciones let-a>
      @if (puedeReimprimir()) {
        <button
          uiBoton
          type="button"
          variante="fantasma"
          data-reimprimir
          [attr.aria-label]="'Reimprimir el comprobante del abono ' + a.folio"
          (click)="reimprimir(a)"
        >
          Reimprimir
        </button>
      }
      @if (a.estado === 'vigente' && puedeCobrar()) {
        <button
          uiBoton
          type="button"
          variante="fantasma"
          data-revertir
          [attr.aria-label]="'Revertir el abono ' + a.folio"
          (click)="revertir(a)"
        >
          Revertir
        </button>
      }
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Abonos {
  private readonly api = inject(FinanzasServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly lista = viewChild(ListaInv);

  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_FIN.abono),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  /** Registrar y revertir mueven dinero de caja. */
  protected readonly puedeCobrar = computed(
    () => this.puedeVer() && tienePermiso(this.sesion.permisos(), PERMISOS_FIN.cobrar),
  );
  /** El comprobante lo da la caja (`GET /pos/comprobantes/{id}`): sin la bandera `venPos` no hay botón. */
  private readonly cajaEncendida = inject(ENTORNO).banderas?.venPos === true;
  protected readonly puedeReimprimir = computed(() => this.cajaEncendida && this.puedeCobrar());
  protected readonly clienteId = signal<string | null>(null);
  /** Cambia al cerrar un panel: el diario se vuelve a leer. */
  private readonly lecturaDelDiario = signal(0);
  /** Abonos y reversas de quien atiende que quedaron sin confirmar en el diario de cobros (IT-285). */
  protected readonly enDuda = computed(() => {
    this.lecturaDelDiario();
    const usuario = this.sesion.usuario();
    const l = usuario ? cobrosPendientesDe(usuario) : [];
    const abonos = l.filter((e) => e.tipo === 'abono').length;
    const reversas = l.filter((e) => e.tipo !== 'abono' && esEntradaDeReversa(e)).length;
    return abonos + reversas > 0 ? { abonos, reversas } : null;
  });

  private readonly celdaEstado = viewChild<TemplateRef<{ $implicit: Abono }>>('celdaEstado');
  private readonly celdaAcciones = viewChild<TemplateRef<{ $implicit: Abono }>>('celdaAcciones');
  protected readonly columnas = computed<ColumnaTabla<Abono>[]>(() => [
    { clave: 'folio', encabezado: 'Folio', tipo: 'codigo', valor: (a) => a.folio },
    { clave: 'cliente', encabezado: 'Cliente', peso: 2, valor: (a) => a.tercero?.nombre ?? '' },
    { clave: 'fecha', encabezado: 'Fecha', valor: (a) => mostrarFecha(a.creadoEn) },
    { clave: 'importe', encabezado: 'Importe', tipo: 'cifra', valor: (a) => importeFin(a.importe) },
    { clave: 'registro', encabezado: 'Registró', valor: (a) => a.registradoPor?.nombre ?? '' },
    { clave: 'estado', encabezado: 'Estado', plantilla: this.celdaEstado() },
    // Dos botones (Reimprimir y Revertir): con peso 1, a 1280 px «Revertir» salía de su columna y no recibía el clic (IT-283).
    { clave: 'acciones', encabezado: 'Acciones', peso: 2, plantilla: this.celdaAcciones() },
  ]);
  protected readonly claveFila = (a: Abono) => a.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarAbonos({ ...p, terceroId: this.clienteId() || null });

  protected async nuevo(): Promise<void> {
    if (!this.puedeCobrar()) return;
    const ref = this.superposicion.abrirPanel<boolean>(AbonoFormulario, {
      titulo: 'Registrar abono',
      ancho: 'amplio',
    });
    const listo = await firstValueFrom(ref.cerrado);
    this.lecturaDelDiario.update((n) => n + 1);
    if (listo) this.lista()?.recargar();
  }

  /** Toda impresión desde la lista es una reimpresión: copia, y queda en bitácora. */
  protected reimprimir(a: Abono): void {
    if (!this.puedeReimprimir()) return;
    abrirComprobante(this.superposicion, a.id, true, 'abono');
  }

  protected async revertir(a: Abono): Promise<void> {
    if (!this.puedeCobrar()) return;
    const ref = this.superposicion.abrirPanel<boolean, { abono: Abono }>(ReversaAbono, {
      titulo: `Revertir el abono ${a.folio}`,
      datos: { abono: a },
      ancho: 'amplio',
    });
    const listo = await firstValueFrom(ref.cerrado);
    this.lecturaDelDiario.update((n) => n + 1);
    if (listo) this.lista()?.recargar();
  }
}
