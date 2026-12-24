import { ENTORNO } from '@nucleo/configuracion/entorno';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  TemplateRef,
  computed,
  effect,
  inject,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { ConexionServicio } from '@nucleo/conexion/conexion.servicio';
import type { ResultadoApi } from '@nucleo/comun/llamar-api';
import { formatearImporte } from '@nucleo/comun/importe';
import { PosServicio } from '@nucleo/pos';
import type { CobradoPor, ErrorDeApi, PendienteDeCobro } from '@nucleo/pos';
import { AnticiposServicio, VentasServicio } from '@nucleo/ventas';
import { ofrecerAnticipos } from './aplicar-anticipo-dialogo';
import { Aviso, Boton, Campo, Insignia, SuperposicionServicio } from '@ui';
import { capturaDeLaSesion } from '../inventarios/captura-sesion';
import { ListaInv } from '../inventarios/lista-inv';
import { mostrarFecha } from '../ter-cat/comun';
import { ControladorDeCobro } from './cobro';
import {
  AVISO_SIN_SERVIDOR,
  CobroDialogo,
  DatosDelDialogoDeCobro,
  ORIGEN_ORDEN_DE_TALLER,
} from './cobro-dialogo';
import { abrirComprobante } from './comprobante';
import { EnvioSinRespuesta } from './envio-sin-respuesta';
import { PERMISOS_VEN } from './permisos';
import { DatosDelSaldoFavor, SaldoFavorDialogo } from './saldo-favor-dialogo';

const SIN_SALDO = new Set(['ven.documento.sin_saldo', 'pos.cobro.excede_saldo']);
/** Una lectura que llegó cuando ya no importaba: se trata como fallida. */
const DESCARTADA = {
  ok: false,
  error: { clase: 'servidor', mensaje: '', recargar: false },
} as const;

/**
 * Pendientes de cobro (IT-033; SPEC-POS-001 §5.1, `POST /pos/cobros`): documentos que otra persona dejó y esta caja puede
 * cobrar, completos o en partes. Un cobro **no mueve inventario** (regla dura 10). Si dos cajas cobran el mismo documento,
 * la segunda ve que ya no tiene saldo y quién lo cobró (criterio 4). Con la respuesta perdida se repite el mismo envío o se
 * consulta si el pago quedó registrado; jamás se cobra otra vez.
 */
/** Visible, sin `inert` ni `aria-hidden` en sus ancestros, habilitado y alcanzable con Tab. */
function esEnfocable(e: HTMLElement): boolean {
  if (!e.isConnected || e.tabIndex < 0 || (e as HTMLInputElement).disabled) return false;
  if (getComputedStyle(e).visibility === 'hidden') return false;
  // `display: none` en cualquier ancestro (jsdom no mide cajas, por eso no se usa `getClientRects`).
  for (let n: HTMLElement | null = e; n; n = n.parentElement)
    if (getComputedStyle(n).display === 'none') return false;
  return e.closest('[inert], [aria-hidden="true"]') === null;
}

@Component({
  selector: 'app-pendientes',
  imports: [Aviso, Boton, Campo, EnvioSinRespuesta, Insignia, ListaInv],
  template: `
    <app-lista-inv
      titulo="Pendientes de cobro"
      etiquetaTabla="Pendientes de cobro"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeCobrar()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para cobrar"
      [revision]="q()"
      tituloVacio="No hay documentos pendientes de cobro"
      descripcionVacio="Cuando alguien deje una venta pendiente de cobro, aparece aquí."
      elementos="documentos"
    >
      <div filtros class="herramientas">
        <ui-campo etiqueta="Folio o cliente" [(valor)]="q" />
      </div>
      @if (otraCaja(); as o) {
        <ui-aviso tono="advertencia" titulo="Ese documento ya lo cobró otra caja" data-otra-caja>
          {{ o }}
        </ui-aviso>
      }
      @if (!conexion.puedeCobrar()) {
        <ui-aviso tono="peligro" data-sin-servidor>{{ sinServidor }}</ui-aviso>
      }
      @if (porResolver(); as p) {
        <ui-aviso
          tono="advertencia"
          [titulo]="'El cobro de ' + p.folio + ' sigue sin resolverse'"
          data-cobro-por-resolver
        >
          Resuélvelo aquí antes de cobrar otro documento.
        </ui-aviso>
        <app-envio-sin-respuesta [controlador]="controlador" />
      }
      @if (cobrado(); as c) {
        <ui-aviso tono="correcto" data-cobro-resuelto>{{ c }}</ui-aviso>
      }
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-cobro-documento>{{ e.mensaje }}</ui-aviso>
      }
    </app-lista-inv>
    <ng-template #celdaFolio let-d>
      {{ d.folio }}
      @if (d.origenTipo === origenDeTaller) {
        <ui-insignia tono="informacion" texto="Taller" data-insignia-taller />
      }
    </ng-template>
    <ng-template #celdaAcciones let-d>
      <button
        uiBoton
        type="button"
        variante="primario"
        tamano="compacto"
        [attr.aria-label]="'Cobrar ' + d.folio"
        [disabled]="ocupado() || porResolver() !== null || !conexion.puedeCobrar()"
        (click)="cobrar(d)"
      >
        Cobrar
      </button>
      @if (puedeSaldoFavor() && d.cliente.id) {
        <button
          uiBoton
          type="button"
          tamano="compacto"
          [attr.aria-label]="'Aplicar saldo a favor a ' + d.folio"
          [disabled]="ocupado() || porResolver()?.documentoId === d.documentoId"
          data-saldo-favor
          (click)="aplicarSaldoFavor(d)"
        >
          Saldo a favor
        </button>
      }
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Pendientes {
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly api = inject(PosServicio);
  private readonly ventas = inject(VentasServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  protected readonly conexion = inject(ConexionServicio);
  protected readonly sinServidor = AVISO_SIN_SERVIDOR;
  private readonly lista = viewChild(ListaInv);
  protected readonly origenDeTaller = ORIGEN_ORDEN_DE_TALLER;
  private readonly tallerEncendido = inject(ENTORNO).banderas?.taller === true;
  private readonly celdaFolio =
    viewChild<TemplateRef<{ $implicit: PendienteDeCobro }>>('celdaFolio');
  private readonly celdaAcciones =
    viewChild<TemplateRef<{ $implicit: PendienteDeCobro }>>('celdaAcciones');
  protected readonly q = signal('');
  protected readonly otraCaja = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly controlador = new ControladorDeCobro(this.api, this.ventas, () =>
    this.sesion.usuario(),
  );

  /** El documento cuyo cobro salió y todavía no se sabe cómo terminó. El controlador solo habla de él. */
  private readonly enviado = signal<PendienteDeCobro | null>(null);
  private readonly dialogoAbierto = signal(false);
  protected readonly cobrado = signal<string | null>(null);
  /** Con el diálogo cerrado y el envío sin resolver, la página lo dice y no deja cobrar otro documento (IT-243, H1). */
  protected readonly porResolver = computed(() => (this.dialogoAbierto() ? null : this.enviado()));

  protected readonly puedeCobrar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_VEN.cobrar),
  );
  private readonly devolucionesEncendidas = inject(ENTORNO).banderas?.devoluciones === true;
  protected readonly puedeSaldoFavor = computed(
    () => this.devolucionesEncendidas && tienePermiso(this.sesion.permisos(), PERMISOS_VEN.vender),
  );
  private readonly anticipos = inject(AnticiposServicio);
  private readonly anticiposEncendidos = inject(ENTORNO).banderas?.anticipos === true;
  private readonly puedeAnticipos = computed(
    () => this.anticiposEncendidos && tienePermiso(this.sesion.permisos(), PERMISOS_VEN.anticipo),
  );
  protected readonly sinPermiso = computed(
    () => this.sesion.permisosListos() && !this.puedeCobrar(),
  );

  protected readonly columnas = computed(() => [
    this.tallerEncendido
      ? { clave: 'folio', encabezado: 'Folio', peso: 2, plantilla: this.celdaFolio() }
      : { clave: 'folio', encabezado: 'Folio', valor: (d: PendienteDeCobro) => d.folio },
    {
      clave: 'cliente',
      encabezado: 'Cliente',
      peso: 2,
      valor: (d: PendienteDeCobro) => d.cliente.nombre,
    },
    { clave: 'vendedor', encabezado: 'Dejó', valor: (d: PendienteDeCobro) => d.vendedor.nombre },
    {
      clave: 'total',
      encabezado: 'Total',
      tipo: 'cifra' as const,
      valor: (d: PendienteDeCobro) => formatearImporte(d.total, d.moneda),
    },
    {
      clave: 'saldo',
      encabezado: 'Por cobrar',
      tipo: 'cifra' as const,
      valor: (d: PendienteDeCobro) => formatearImporte(d.saldoPorPagar, d.moneda),
    },
    {
      clave: 'fecha',
      encabezado: 'Desde',
      valor: (d: PendienteDeCobro) => mostrarFecha(d.creadoEn),
    },
    // Diseño 2026-12: Cobrar y Saldo a favor caben completos en la fila compacta.
    {
      clave: 'acciones',
      encabezado: 'Acciones',
      peso: 3,
      minimo: 5,
      plantilla: this.celdaAcciones(),
    },
  ]);
  protected readonly claveFila = (d: PendienteDeCobro) => d.documentoId;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarPendientes({ ...p, ...(this.q().trim() ? { q: this.q().trim() } : {}) });

  /** Cambia al salir la sesión y al destruirse: lo que venga de antes ya no sigue (IT-185). */
  private vigencia = 0;

  constructor() {
    capturaDeLaSesion(
      () => this.controlador.sinRespuesta,
      () => {
        this.cortar();
        this.otraCaja.set(null);
        this.error.set(null);
        this.ocupado.set(false);
        this.enviado.set(null);
        this.cobrado.set(null);
      },
    );
    // Lo que se resuelve desde la página (reintentar, consultar o cancelar) se dice con el folio del documento enviado.
    effect(() => {
      const d = this.porResolver();
      const fase = this.controlador.fase();
      if (!d || (fase !== 'registrado' && fase !== 'captura')) return;
      untracked(() => this.alResolverDesdeLaPagina(d, fase === 'registrado'));
    });
    inject(DestroyRef).onDestroy(() => this.cortar());
  }

  private alResolverDesdeLaPagina(d: PendienteDeCobro, registrado: boolean): void {
    const e = this.controlador.error();
    this.enviado.set(null);
    if (registrado) {
      this.cobrado.set(`El cobro de ${d.folio} quedó registrado. No se cobró de nuevo.`);
      this.controlador.nuevaVenta();
    } else if (e?.codigo && SIN_SALDO.has(e.codigo)) this.explicarOtraCaja(d, e);
    else this.error.set(e);
    this.lista()?.recargar();
  }

  /** El envío no pasa a otra persona: no lo ve ni lo reintenta, y su entrada se queda a nombre de quien lo envió. */
  private cortar(): void {
    this.vigencia++;
    this.controlador.descartar();
  }

  /** Aplica el saldo a favor del cliente antes de cobrar el resto (SPEC-VEN-003 §5.1): no pasa por caja ni mueve inventario. */
  protected aplicarSaldoFavor(d: PendienteDeCobro): void {
    const datos: DatosDelSaldoFavor = {
      documentoId: d.documentoId,
      folio: d.folio,
      clienteId: d.cliente.id,
    };
    const ref = this.superposicion.abrirDialogo<boolean, DatosDelSaldoFavor>(SaldoFavorDialogo, {
      titulo: `Saldo a favor para ${d.folio}`,
      datos,
    });
    ref.cerrado.subscribe(() => this.lista()?.recargar());
  }

  /** Con anticipos del cliente, primero se ofrecen; lo que quede es lo que se cobra (SPEC-VEN-003 §5.1, T7). */
  protected cobrar(d: PendienteDeCobro): void {
    if (this.enviado() || !this.conexion.puedeCobrar()) return;
    if (this.puedeAnticipos() && d.cliente.id) void this.cobrarConAnticipos(d, d.cliente.id);
    else this.abrirCobro(d);
  }

  private async cobrarConAnticipos(d: PendienteDeCobro, clienteId: string): Promise<void> {
    if (this.ocupado()) return;
    this.ocupado.set(true);
    const vigencia = this.vigencia;
    const lecturas = this.lecturasVigentes(vigencia);
    const r = await ofrecerAnticipos(
      this.superposicion,
      lecturas.anticipos,
      lecturas.ventas,
      this.sesion.usuario(),
      { documentoId: d.documentoId, folio: d.folio, clienteId },
      d.saldoPorPagar,
    );
    if (vigencia !== this.vigencia) return;
    this.ocupado.set(false);
    if (r) this.abrirCobro({ ...d, saldoPorPagar: r.cobrar });
    else this.lista()?.recargar();
  }

  /**
   * Lo que `ofrecerAnticipos` lee antes de abrir su diálogo. Si la respuesta llega con otra sesión o con la pantalla
   * destruida, se entrega como fallo: así no pide nada más ni abre el diálogo de anticipos (IT-192).
   */
  private lecturasVigentes(vigencia: number) {
    const vigente = async <T>(lectura: Promise<ResultadoApi<T>>): Promise<ResultadoApi<T>> => {
      const r = await lectura;
      return vigencia === this.vigencia ? r : DESCARTADA;
    };
    const anticipos = {
      listar: (p: Parameters<AnticiposServicio['listar']>[0]) => vigente(this.anticipos.listar(p)),
    };
    const ventas = {
      obtenerDocumento: (id: string) => vigente(this.ventas.obtenerDocumento(id)),
    };
    return {
      anticipos: anticipos as unknown as AnticiposServicio,
      ventas: ventas as unknown as VentasServicio,
    };
  }

  private abrirCobro(d: PendienteDeCobro): void {
    // Con un envío sin resolver, un diálogo con otro título enseñaría el estado de ese envío.
    if (this.enviado()) return;
    this.otraCaja.set(null);
    this.error.set(null);
    this.cobrado.set(null);
    this.controlador.nuevaVenta();
    const vigencia = this.vigencia;
    const abridor = document.activeElement instanceof HTMLElement ? document.activeElement : null;
    const datos: DatosDelDialogoDeCobro = {
      controlador: this.controlador,
      total: d.saldoPorPagar,
      moneda: d.moneda ?? 'MXN',
      etiquetaTotal: `Por cobrar de ${d.folio}`,
      origenTipo: this.tallerEncendido ? d.origenTipo : undefined,
      parcial: true,
      esVenta: true,
      enviar: async (pagos) => {
        // Un diálogo que sobrevivió a su sesión no cobra con la de otra persona.
        if (vigencia !== this.vigencia) return ref.cerrar();
        this.enviado.set(d);
        await this.controlador.cobrarDocumento({
          documentoTipo: 'ven.documento',
          documentoId: d.documentoId,
          pagos,
        });
        const e = this.controlador.error();
        if (e?.codigo && SIN_SALDO.has(e.codigo)) {
          this.controlador.cancelarEnvio();
          ref.cerrar();
          this.explicarOtraCaja(d, e);
          this.lista()?.recargar();
        }
      },
      imprimir: (id) => this.imprimir(id),
    };
    const ref = this.superposicion.abrirDialogo<'nueva', DatosDelDialogoDeCobro>(CobroDialogo, {
      titulo: `Cobrar ${d.folio}`,
      datos,
      ancho: 'amplio',
    });
    this.dialogoAbierto.set(true);
    ref.cerrado.subscribe(() => {
      const fase = this.controlador.fase();
      if (fase === 'registrado') this.controlador.nuevaVenta();
      if (fase === 'registrado' || fase === 'captura') this.enviado.set(null);
      this.dialogoAbierto.set(false);
      this.lista()?.recargar();
      this.devolverFoco(abridor, d.folio);
    });
  }

  /**
   * CP-POS-55: al recargar la lista las filas se vuelven a pintar y el control que abrió el cobro puede ya no existir;
   * el foco no se pierde en `body`: vuelve a ese control, o al «Cobrar» del mismo documento, o al primer botón útil.
   */
  private devolverFoco(abridor: HTMLElement | null, folio: string): void {
    const poner = (): boolean => {
      // Si la pantalla se recreó o se destruyó mientras tanto (CP-POS-55), el foco se busca en el área de trabajo viva.
      const propia = this.anfitrion.nativeElement;
      const raiz = propia.isConnected
        ? propia
        : (document.getElementById('area-trabajo') ?? propia);
      // El foco ya está en la pantalla: nada que hacer. Si sigue en el diálogo que se cierra, tampoco cuenta.
      if (raiz.contains(document.activeElement)) return true;
      // Candidatos en orden de preferencia; el primero que realmente reciba el foco gana (CP-POS-55, IT-776e).
      const candidatos: (HTMLElement | null | undefined)[] = [
        abridor,
        raiz.querySelector<HTMLElement>(`button[aria-label="Cobrar ${CSS.escape(folio)}"]`),
        // Cobrado el documento, su fila ya no existe y la lista puede quedar vacía: el filtro siempre está.
        ...Array.from(raiz.querySelectorAll<HTMLInputElement>('input')).filter(
          (i) => i.labels?.[0]?.textContent?.includes('Folio o cliente') === true,
        ),
        ...Array.from(raiz.querySelectorAll<HTMLElement>('input, button')),
      ];
      for (const c of candidatos) {
        if (!c || !esEnfocable(c)) continue;
        c.focus();
        if (raiz.contains(document.activeElement)) break;
      }
      return raiz.contains(document.activeElement);
    };
    // El diálogo sale con una animación y la lista se recarga después: se reintenta cada 100 ms, hasta 2 s, hasta que el
    // foco esté dentro de la pantalla (CP-POS-55: en la CI el foco quedaba en el diálogo hasta salir y luego en body).
    let intentos = 0;
    const reintentar = () => {
      // Tras enfocar se sigue vigilando 0,8 s: la recarga puede quitar la fila que tenía el foco.
      if ((poner() && intentos >= 8) || ++intentos > 20) return;
      setTimeout(reintentar, 100);
    };
    setTimeout(reintentar);
  }

  private readonly impresos = new Set<string>();

  /** La primera impresión no es copia; toda otra es reimpresión y queda en bitácora (SPEC-POS-001 §5.1). */
  private imprimir(documentoId: string): void {
    const copia = this.impresos.has(documentoId);
    this.impresos.add(documentoId);
    abrirComprobante(this.superposicion, documentoId, copia);
  }

  /**
   * La segunda caja ve el saldo que dejó la primera y quién cobró, con lo que el 422 trae al nivel del error: `cobradoPor`,
   * `caja` y `cobradoEn` (DEC-137, punto 3). Lo que no venga no se inventa.
   */
  private explicarOtraCaja(d: PendienteDeCobro, e: ErrorDeApi): void {
    const c = (e.cuerpo ?? {}) as CobradoPor;
    const quien = c.cobradoPor?.nombre ? ` Lo cobró ${c.cobradoPor.nombre}` : '';
    const nombreCaja = typeof c.caja === 'string' ? c.caja : (c.caja?.nombre ?? c.caja?.clave);
    const donde = nombreCaja ? ` en ${nombreCaja}` : '';
    const cuando = c.cobradoEn ? ` a las ${mostrarFecha(c.cobradoEn).slice(11)}` : '';
    const punto = quien ? '.' : '';
    const resto =
      typeof c.saldoPorPagar === 'number'
        ? ` Saldo por cobrar ahora: ${formatearImporte(c.saldoPorPagar, d.moneda ?? 'MXN')}.`
        : '';
    this.otraCaja.set(`${e.mensaje}${quien}${donde}${cuando}${punto}${resto}`);
  }
}
