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
import { ENTORNO, SesionServicio, tienePermiso } from '@nucleo';
import {
  AVISO_SIN_PESTANA_AL_COMPROBAR,
  pestanaDisponible,
} from '@nucleo/comun/operacion-con-diario';
import { FinanzasServicio } from '@nucleo/finanzas';
import { PosServicio, cobroSinResolverDe, cobrosPendientesDe } from '@nucleo/pos';
import type { Abono } from '@nucleo/finanzas';
import { VentasServicio } from '@nucleo/ventas';
import { Aviso, Boton, Insignia, SuperposicionServicio } from '@ui';
import { ColumnaTabla } from '@ui/pesados';
import { SelectorTercero } from '../compras/selector-tercero';
import { capturaDeLaSesion } from '../inventarios/captura-sesion';
import { ListaInv } from '../inventarios/lista-inv';
import { mostrarFecha } from '../ter-cat/comun';
import { ControladorDeCobro, TEXTOS_DE_RECUPERACION } from '../ventas/cobro';
import { abrirComprobante } from '../ventas/comprobante';
import { AbonoFormulario } from './abono-formulario';
import { adaptadorDePos } from './adaptador-de-pos';
import { importeFin } from './comun-fin';
import { PERMISOS_FIN } from './permisos';
import {
  AVISO_REVERSA_EN_OTRA_PESTANA,
  AVISO_REVERSA_NO_QUEDO,
  ReversaAbono,
  esEntradaDeReversa,
} from './reversa-abono';

export const AVISO_REVERSA_SIGUE_SIN_SABERSE =
  'Sigue sin saberse si la reversa quedó registrada. No la repitas: consúltala de nuevo en un momento.';

/** Las entradas del diario de cobros que son una reversa de abono (el cobro de un abono es de tipo `abono`). */
const esReversaEnDuda = (e: { tipo: string; documentoId: string; ruta?: string }): boolean =>
  e.tipo !== 'abono' && esEntradaDeReversa(e);

/**
 * Abonos (IT-038; SPEC-FIN-001 §5.1, FR-FIN-004, BR-FIN-003). Se registra un abono (el dinero entra por caja) y se revierte
 * uno registrado por error, con autorización. Un abono no se edita ni se borra: se revierte completo y se vuelve a capturar.
 * Registrar y revertir mueven dinero de caja, así que piden también `pos.cobro.registrar`. Reimprimir un comprobante anterior
 * (IT-106; FR-POS-005) lo pide también, con la caja encendida (`venPos`): siempre sale como copia.
 *
 * Al volver a la lista (IT-285) se avisa si quien atiende dejó un abono o una reversa sin confirmar. El abono se resuelve
 * abriendo «Registrar abono». La reversa se puede consultar desde el propio aviso (IT-290): si el abono ya sale «Revertido»
 * no tiene «Revertir» con que resolverla. Es la misma consulta y sonda del panel; sin respuesta definitiva el aviso sigue.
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
              Hay una reversa de abono de la que no se sabe si quedó registrada. Consúltala antes de
              repetirla.
            </span>
            <button
              uiBoton
              type="button"
              data-consultar-reversas
              [disabled]="consultando()"
              (click)="consultarReversas()"
            >
              {{ consultando() ? 'Consultando…' : 'Consultar si la reversa quedó registrada' }}
            </button>
          }
        </ui-aviso>
      }
      @for (t of resultados(); track t) {
        <ui-aviso filtros tono="informacion" role="status" data-resultado-reversa>{{ t }}</ui-aviso>
      }
      <div filtros class="herramientas">
        <app-selector-tercero
          combo
          todos="Todos los clientes"
          etiqueta="Cliente"
          rol="cliente"
          [(valor)]="clienteId"
        />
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
          tamano="compacto"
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
          tamano="compacto"
          uiBoton
          type="button"
          variante="fantasma"
          data-revertir
          [disabled]="consultando()"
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
  private readonly pos = inject(PosServicio);
  private readonly ventas = inject(VentasServicio);

  protected readonly consultando = signal(false);
  /** Lo que se supo al consultar las reversas desde el aviso. */
  protected readonly resultados = signal<readonly string[]>([]);
  private controlador: ControladorDeCobro | null = null;
  /** Cambia al salir la sesión y al destruirse: lo consultado no se le enseña a quien venga después. */
  private vigencia = 0;

  constructor() {
    const cortar = () => {
      this.vigencia++;
      this.controlador?.descartar();
      this.controlador = null;
      this.consultando.set(false);
      this.resultados.set([]);
    };
    capturaDeLaSesion(() => false, cortar);
    inject(DestroyRef).onDestroy(cortar);
  }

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
    const reversas = l.filter(esReversaEnDuda).length;
    return abonos + reversas > 0 ? { abonos, reversas } : null;
  });

  private readonly celdaEstado = viewChild<TemplateRef<{ $implicit: Abono }>>('celdaEstado');
  private readonly celdaAcciones = viewChild<TemplateRef<{ $implicit: Abono }>>('celdaAcciones');
  protected readonly columnas = computed<ColumnaTabla<Abono>[]>(() => [
    { clave: 'folio', encabezado: 'Folio', tipo: 'codigo', valor: (a) => a.folio },
    { clave: 'cliente', encabezado: 'Cliente', peso: 2, valor: (a) => a.tercero?.nombre ?? '' },
    { clave: 'fecha', encabezado: 'Fecha', valor: (a) => mostrarFecha(a.creadoEn) },
    { clave: 'importe', encabezado: 'Importe', tipo: 'cifra', valor: (a) => importeFin(a.importe) },
    // El descuento por liquidación (SPEC-FIN-001 §15.6) va aparte: «Importe» es solo el dinero cobrado.
    {
      clave: 'descontado',
      encabezado: 'Descontado',
      tipo: 'cifra',
      valor: (a) => (a.descuento ? importeFin(a.descuento.importe) : ''),
    },
    { clave: 'registro', encabezado: 'Registró', valor: (a) => a.registradoPor?.nombre ?? '' },
    { clave: 'estado', encabezado: 'Estado', peso: 2, minimo: 4, plantilla: this.celdaEstado() },
    // Dos botones (Reimprimir y Revertir): con peso 1, a 1280 px «Revertir» salía de su columna y no recibía el clic (IT-283).
    { clave: 'acciones', encabezado: 'Acciones', peso: 2, plantilla: this.celdaAcciones() },
  ]);
  protected readonly claveFila = (a: Abono) => a.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarAbonos({ ...p, terceroId: this.clienteId() || null });

  /**
   * Pregunta por las reversas sin confirmar de quien atiende, como al abrir «Revertir» (consulta y, con 404, sonda). Solo el
   * controlador borra una entrada, y solo con respuesta definitiva. La que tiene otra pestaña viva no se toca.
   */
  protected async consultarReversas(): Promise<void> {
    const usuario = this.sesion.usuario();
    if (!usuario || !this.puedeCobrar() || this.consultando()) return;
    const vigencia = this.vigencia;
    this.consultando.set(true);
    this.resultados.set([]);
    const disponible = await pestanaDisponible();
    if (vigencia !== this.vigencia) return;
    const dichos = new Set<string>();
    let registrada = false;
    if (!disponible) dichos.add(AVISO_SIN_PESTANA_AL_COMPROBAR);
    for (const e of disponible ? cobrosPendientesDe(usuario).filter(esReversaEnDuda) : []) {
      const previa = cobroSinResolverDe(usuario, e.documentoId);
      if (!previa) {
        dichos.add(AVISO_REVERSA_EN_OTRA_PESTANA);
        continue;
      }
      const c = (this.controlador = new ControladorDeCobro(
        // Aquí solo se consulta: desde la lista no sale ningún envío.
        adaptadorDePos(this.pos, () => Promise.reject(new Error('Desde la lista no se envía')), {
          tipo: 'reembolso',
        }),
        this.ventas,
        () => this.sesion.usuario(),
      ));
      await c.recuperar(previa);
      if (vigencia !== this.vigencia) return;
      const fase = c.fase();
      c.descartar();
      if (fase === 'registrado') {
        registrada = true;
        dichos.add(TEXTOS_DE_RECUPERACION.reversa.si());
      } else if (fase === 'no-registrado') dichos.add(AVISO_REVERSA_NO_QUEDO);
      else dichos.add(AVISO_REVERSA_SIGUE_SIN_SABERSE);
    }
    this.controlador = null;
    this.consultando.set(false);
    this.resultados.set([...dichos]);
    this.lecturaDelDiario.update((n) => n + 1);
    // Si quedó registrada, la lista pudo leerse antes: se vuelve a pedir.
    if (registrada) this.lista()?.recargar();
  }

  protected async nuevo(): Promise<void> {
    if (!this.puedeCobrar()) return;
    this.resultados.set([]);
    const ref = this.superposicion.abrirPanel<boolean>(AbonoFormulario, {
      titulo: 'Registrar abono',
      ancho: 'amplio',
    });
    await firstValueFrom(ref.cerrado);
    this.lecturaDelDiario.update((n) => n + 1);
    // Con Esc o la X no hay resultado aunque haya quedado registrado: se relee siempre (IT-340).
    this.lista()?.recargar();
  }

  /** Toda impresión desde la lista es una reimpresión: copia, y queda en bitácora. */
  protected reimprimir(a: Abono): void {
    if (!this.puedeReimprimir()) return;
    abrirComprobante(this.superposicion, a.id, true, 'abono');
  }

  protected async revertir(a: Abono): Promise<void> {
    if (!this.puedeCobrar() || this.consultando()) return;
    this.resultados.set([]);
    const ref = this.superposicion.abrirPanel<boolean, { abono: Abono }>(ReversaAbono, {
      titulo: `Revertir el abono ${a.folio}`,
      datos: { abono: a },
      ancho: 'amplio',
    });
    await firstValueFrom(ref.cerrado);
    this.lecturaDelDiario.update((n) => n + 1);
    // Con Esc o la X no hay resultado aunque haya quedado registrado: se relee siempre (IT-340).
    this.lista()?.recargar();
  }
}
