import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  inject,
  signal,
} from '@angular/core';
import { SesionServicio } from '@nucleo';
import { esMayor } from '@nucleo/comun/decimal';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { MENSAJE_COMA, formatearImporte, leerImporte } from '@nucleo/comun/importe';
import type { ResultadoApi } from '@nucleo/comun/llamar-api';
import {
  AVISO_SIN_PESTANA_AL_COMPROBAR,
  OperacionConDiario,
} from '@nucleo/comun/operacion-con-diario';
import { AnticiposServicio, VentasServicio } from '@nucleo/ventas';
import type { Anticipo, AnticipoAplicado, DocumentoDetalle, ErrorDeApi } from '@nucleo/ventas';
import { INTERVALO_DEL_LATIDO_MS, diarioDeAplicaciones } from '@nucleo/ventas/diario-de-dinero';
import type { EntradaDeAplicacion } from '@nucleo/ventas/diario-de-dinero';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { Selector } from '@ui/pesados';
import { firstValueFrom } from 'rxjs';

export interface DatosDeAplicarAnticipo {
  readonly documentoId: string;
  readonly folio: string;
  readonly clienteId: string;
}

/** Lo que falta por cobrar cuando la persona decide seguir al cobro. Sin él (cerrar, Escape) el documento queda pendiente. */
export interface SeguirAlCobro {
  readonly cobrar: number;
}

interface DatosDelEnvio {
  readonly aplicacionId: string;
  readonly documentoId: string;
  readonly anticipoId: string;
}

const SALDOS = { pagina: 1, tamano: 200, conSaldo: true } as const;

/** Un anticipo con origen solo se aplica a documentos de ese origen; sin él, a cualquiera del cliente (SPEC-VEN-003 §5.1). */
const aplicableA = (a: Anticipo, d: DocumentoDetalle) =>
  !a.origen || (a.origen.tipo === d.origen?.tipo && a.origen.id === d.origen.id);

/**
 * Antes de cobrar un documento (SPEC-VEN-003 §5.1): si el cliente tiene anticipos con saldo, o quedó una aplicación sin
 * confirmar, abre el diálogo; si no, sigue directo con `saldoPorPagar`. `null`: no se cobra, el documento queda pendiente.
 */
export async function ofrecerAnticipos(
  superposicion: SuperposicionServicio,
  api: AnticiposServicio,
  ventas: VentasServicio,
  usuarioId: string | null,
  datos: DatosDeAplicarAnticipo,
  saldoPorPagar: number,
): Promise<SeguirAlCobro | null> {
  const sinConfirmar =
    usuarioId !== null &&
    diarioDeAplicaciones.pendientesDe(
      usuarioId,
      Date.now(),
      (e) => e.documentoId === datos.documentoId,
    ).length > 0;
  if (!sinConfirmar) {
    const r = await api.listar({ ...SALDOS, clienteId: datos.clienteId });
    // Sin poder consultarlos se cobra como siempre: no hay aplicación en el aire.
    if (!r.ok || r.valor.datos.length === 0) return { cobrar: saldoPorPagar };
    // Si todos traen origen hay que leer el documento: los de otro origen no se ofrecen.
    if (r.valor.datos.every((a) => a.origen)) {
      const d = await ventas.obtenerDocumento(datos.documentoId);
      if (!d.ok || !r.valor.datos.some((a) => aplicableA(a, d.valor)))
        return { cobrar: saldoPorPagar };
    }
  }
  return abrirAplicarAnticipo(superposicion, datos);
}

export async function abrirAplicarAnticipo(
  superposicion: SuperposicionServicio,
  datos: DatosDeAplicarAnticipo,
): Promise<SeguirAlCobro | null> {
  const ref = superposicion.abrirDialogo<SeguirAlCobro, DatosDeAplicarAnticipo>(
    AplicarAnticipoDialogo,
    { titulo: `Anticipos para ${datos.folio}`, datos },
  );
  return (await firstValueFrom(ref.cerrado)) ?? null;
}

/**
 * Aplicar anticipos del cliente a un documento por cobrar (IT-102; SPEC-VEN-003 §5.1, `aplicar`). No pasa por caja. Lo
 * aplicado y los saldos los dice el servidor. Con la respuesta perdida solo se repite el mismo envío o se consulta si la
 * aplicación está en el anticipo; mientras no se sepa no se aplica otra ni se sigue al cobro.
 */
@Component({
  selector: 'app-aplicar-anticipo-dialogo',
  imports: [Aviso, Boton, Campo, Selector],
  template: `
    <!-- IT-1059 (DEC-330 punto 6): Enter aplica solo con el importe capturado y a la vista; Esc cierra sin aplicar. -->
    <form class="formulario" novalidate (submit)="aplicar($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-anticipo>{{ e.mensaje }}</ui-aviso>
      }
      @if (aviso(); as a) {
        <ui-aviso tono="correcto" data-aplicado>{{ a }}</ui-aviso>
      }
      @if (op.sinPestana()) {
        <ui-aviso tono="peligro" data-sin-pestana>{{ avisoSinPestana }}</ui-aviso>
      }
      @switch (op.fase()) {
        @case ('por-confirmar') {
          <ui-aviso tono="advertencia" titulo="No sabemos si se aplicó" data-por-confirmar>
            No se recibió respuesta. No lo captures de nuevo.
            <button
              uiBoton
              type="button"
              variante="primario"
              data-reintentar
              (click)="reintentar()"
            >
              Reintentar con los mismos datos
            </button>
            <button uiBoton type="button" data-consultar (click)="consultar()">
              Consultar si ya se registró
            </button>
          </ui-aviso>
        }
        @case ('no-registrada') {
          <ui-aviso
            tono="advertencia"
            titulo="La aplicación no quedó registrada"
            data-no-registrada
          >
            @if (op.hayEnvio) {
              <button uiBoton type="button" data-repetir (click)="reintentar()">Repetirla</button>
            }
            <button uiBoton type="button" data-descartar (click)="op.cancelarEnvio()">
              Capturar de nuevo
            </button>
          </ui-aviso>
        }
        @case ('otra-pestana') {
          <ui-aviso tono="informacion" data-otra-pestana>
            Otra pestaña está aplicando un anticipo a este documento.
            <button uiBoton type="button" (click)="consultar()">Comprobar de nuevo</button>
          </ui-aviso>
        }
      }
      @if (dudosa()) {
        <ui-aviso tono="advertencia" data-dudosa>
          No se pudo comprobar una aplicación anterior. No se aplica ni se cobra hasta saberlo; el
          documento queda pendiente de cobro.
          <button uiBoton type="button" data-consultar-anterior (click)="consultarAnteriores()">
            Consultar si ya se registró
          </button>
        </ui-aviso>
      }
      @if (doc(); as d) {
        <dl class="resumen">
          <dt>Documento</dt>
          <dd>{{ d.folio }}</dd>
          <dt>Por cobrar</dt>
          <dd data-por-cobrar>
            {{
              sinDocumento() ? 'Sin releer' : leyendo() ? 'Releyendo…' : importe(d.saldoPorPagar)
            }}
          </dd>
        </dl>
        @if (leyendo() || sinLista()) {
          <!-- Sin lectura nueva no se muestran saldos viejos ni se dice que no hay anticipos. -->
        } @else if (anticipos().length === 0) {
          <p class="texto" data-sin-anticipos>El cliente no tiene anticipos con saldo.</p>
        } @else if (conSaldoPorCobrar()) {
          <ui-selector
            etiqueta="Anticipo"
            marcador="Elija un anticipo"
            [opciones]="opciones()"
            [deshabilitado]="bloqueado()"
            [valor]="anticipoId()"
            (valorChange)="elegir($event)"
          />
          <ui-campo
            etiqueta="Importe a aplicar"
            [valor]="texto()"
            [error]="errorDeImporte()"
            [deshabilitado]="bloqueado()"
            (valorChange)="texto.set($event)"
          />
        }
        <!-- Cancelar a la izquierda («Dejar pendiente»), «Cobrar resto» en medio y «Aplicar anticipo» a la derecha. -->
        <div class="acciones">
          <button uiBoton type="button" variante="fantasma" data-dejar (click)="ref.cerrar()">
            {{ conSaldoPorCobrar() ? 'Dejar pendiente de cobro' : 'Listo' }}
          </button>
          @if (conSaldoPorCobrar() && !leyendo()) {
            <button
              uiBoton
              type="button"
              [variante]="capturaVisible() ? 'secundario' : 'primario'"
              data-cobrar-resto
              [disabled]="bloqueado()"
              (click)="ref.cerrar({ cobrar: d.saldoPorPagar })"
            >
              Cobrar {{ importe(d.saldoPorPagar) }}
            </button>
          }
          @if (capturaVisible()) {
            <button
              uiBoton
              type="submit"
              variante="primario"
              data-aplicar
              [disabled]="bloqueado() || importeValido() === null"
            >
              Aplicar anticipo
            </button>
          }
        </div>
      } @else if (!error()) {
        <p class="texto" role="status">Leyendo el documento…</p>
      }
    </form>
  `,
  styleUrls: ['../ter-cat/estilos.css', './estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AplicarAnticipoDialogo {
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeAplicarAnticipo;
  protected readonly ref = inject<RefSuperposicion<SeguirAlCobro>>(RefSuperposicion);
  private readonly api = inject(AnticiposServicio);
  private readonly ventas = inject(VentasServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly inyector = inject(Injector);

  protected readonly doc = signal<DocumentoDetalle | null>(null);
  protected readonly anticipos = signal<readonly Anticipo[]>([]);
  protected readonly anticipoId = signal<string | null>(null);
  protected readonly texto = signal('');
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly aviso = signal<string | null>(null);
  protected readonly leyendo = signal(true);
  /** La última lectura del documento o de los anticipos falló: lo que hubiera en pantalla ya no vale. */
  protected readonly sinDocumento = signal(false);
  protected readonly sinLista = signal(false);
  private aplicacionId = uuidV7();

  protected readonly op = new OperacionConDiario<DatosDelEnvio, ResultadoApi<AnticipoAplicado>>({
    usuarioId: () => this.sesion.usuario(),
    consulta: (d) => this.estaAplicada(d),
    // H8 (DEC-214): ante un 404 se sondea `/ven/anticipos/{id}/aplicar` con la clave de la entrada.
    sonda: (d, clave) =>
      this.api.sondar({ tipo: 'aplicar-anticipo', anticipoId: d.anticipoId }, clave),
    idDe: (d) => d.aplicacionId,
    grupoDe: (d) => d.documentoId,
    claseDe: () => 'aplicacion',
    // Mueve saldo de dinero: sin anotar en el diario no sale (DEC-196).
    anotar: (usuarioId, d, clave) => diarioDeAplicaciones.anotar({ usuarioId, clave, ...d }),
    exigeDiario: () => true,
    renovarLatido: (id) => diarioDeAplicaciones.renovarLatido(id),
    sinResolver: (u, doc) =>
      diarioDeAplicaciones.sinResolver(u, Date.now(), (e) => e.documentoId === doc).map(aEntrada),
    deOtraPestana: (u, doc) =>
      diarioDeAplicaciones.deOtraPestana(u, Date.now(), (e) => e.documentoId === doc).map(aEntrada),
    tomar: (id, ahora, abandonada) => diarioDeAplicaciones.tomar(id, ahora, abandonada),
    resolver: (id) => diarioDeAplicaciones.resolver(id),
    intervaloDelLatidoMs: INTERVALO_DEL_LATIDO_MS,
  });

  protected readonly avisoSinPestana = AVISO_SIN_PESTANA_AL_COMPROBAR;
  protected readonly dudosa = computed(() =>
    this.op.recuperadas().some((r) => r.existe === 'desconocido'),
  );
  protected readonly bloqueado = computed(
    () => this.leyendo() || this.op.fase() !== 'libre' || this.dudosa(),
  );
  protected readonly conSaldoPorCobrar = computed(() => {
    const d = this.doc();
    return d !== null && d.estado === 'confirmado' && esMayor(d.saldoPorPagar, 0);
  });
  /** El selector y el importe están a la vista: hay lectura nueva, anticipos y saldo por cobrar. */
  protected readonly capturaVisible = computed(
    () =>
      !this.leyendo() &&
      !this.sinLista() &&
      this.anticipos().length > 0 &&
      this.conSaldoPorCobrar(),
  );
  private readonly elegido = computed(
    () => this.anticipos().find((a) => a.id === this.anticipoId()) ?? null,
  );
  protected readonly opciones = computed(() =>
    this.anticipos().map((a) => ({
      valor: a.id,
      etiqueta: `${a.folio} · saldo ${formatearImporte(a.saldo, a.moneda)}`,
    })),
  );
  protected readonly errorDeImporte = computed<string | null>(() => {
    const t = this.texto().trim();
    const a = this.elegido();
    const d = this.doc();
    if (t === '' || !a || !d) return null;
    if (t.includes(',')) return MENSAJE_COMA;
    const n = leerImporte(t);
    if (n === null || !esMayor(n, 0))
      return 'Escriba un importe mayor que cero, con punto decimal.';
    if (esMayor(n, a.saldo)) return 'El anticipo no tiene tanto saldo.';
    if (esMayor(n, d.saldoPorPagar)) return 'No puede ser mayor que lo que falta por cobrar.';
    return null;
  });
  protected readonly importeValido = computed<number | null>(() =>
    this.elegido() && this.errorDeImporte() === null ? leerImporte(this.texto()) : null,
  );

  constructor() {
    inject(DestroyRef).onDestroy(() => this.op.descartar());
    void this.iniciar();
  }

  protected importe(n: number): string {
    return formatearImporte(n, this.doc()?.moneda ?? 'MXN');
  }

  protected elegir(id: string | null): void {
    this.anticipoId.set(id);
    const a = this.elegido();
    const d = this.doc();
    // Se propone lo más que cabe: el menor entre el saldo del anticipo y lo que falta por cobrar.
    this.texto.set(
      a && d ? String(esMayor(a.saldo, d.saldoPorPagar) ? d.saldoPorPagar : a.saldo) : '',
    );
    this.enfocar();
  }

  /**
   * IT-1059 (DEC-330 punto 6): con un anticipo elegido el cursor queda en el importe, con lo propuesto seleccionado
   * para que escribir lo reemplace; sin anticipo elegido, en el selector.
   */
  private enfocar(): void {
    afterNextRender(
      () => {
        const raiz = this.host.nativeElement;
        if (this.elegido()) {
          const campo = raiz.querySelector<HTMLInputElement>('ui-campo input');
          campo?.focus();
          campo?.select();
        } else raiz.querySelector<HTMLElement>('ui-selector [role="combobox"]')?.focus();
      },
      { injector: this.inyector },
    );
  }

  /** Envío del formulario (Enter o «Aplicar anticipo»): solo con un importe válido, a la vista y sin nada en el aire. */
  protected async aplicar(evento?: Event): Promise<void> {
    evento?.preventDefault();
    const a = this.elegido();
    const n = this.importeValido();
    if (!this.capturaVisible() || this.bloqueado() || !a || n === null) return;
    this.error.set(null);
    this.aviso.set(null);
    const cuerpo = {
      aplicacionId: this.aplicacionId,
      documentoId: this.datos.documentoId,
      importe: n,
      version: a.version,
    };
    const datos = {
      aplicacionId: this.aplicacionId,
      documentoId: this.datos.documentoId,
      anticipoId: a.id,
    };
    await this.resolver(await this.op.enviar(datos, (k) => this.api.aplicar(a.id, cuerpo, k)));
  }

  protected async reintentar(): Promise<void> {
    await this.resolver(await this.op.reintentar());
  }

  protected async consultar(): Promise<void> {
    if ((await this.op.consultar()) === 'si') await this.yaAplicada();
  }

  protected async consultarAnteriores(): Promise<void> {
    await this.op.consultarRecuperadas();
    if (!this.dudosa()) await this.leer();
  }

  private async iniciar(): Promise<void> {
    const r = await this.op.recuperar(this.datos.documentoId);
    if (r.some((x) => x.existe === 'si'))
      this.aviso.set('Una aplicación anterior sí quedó registrada: no se aplicó otra vez.');
    await this.leer();
    this.enfocar();
  }

  /** Dice qué no se pudo leer; `null` si se leyeron el documento y los anticipos. */
  private async leer(): Promise<'el saldo' | 'la lista de anticipos' | null> {
    this.leyendo.set(true);
    const [d, a] = await Promise.all([
      this.ventas.obtenerDocumento(this.datos.documentoId),
      this.api.listar({ ...SALDOS, clienteId: this.datos.clienteId }),
    ]);
    this.sinLista.set(!a.ok);
    this.sinDocumento.set(!d.ok);
    if (!a.ok) {
      this.anticipos.set([]);
      this.error.set(a.error);
    } else if (d.ok) this.anticipos.set(a.valor.datos.filter((x) => aplicableA(x, d.valor)));
    if (d.ok) this.doc.set(d.valor);
    else this.error.set(d.error);
    this.anticipoId.set(null);
    this.texto.set('');
    // Sin lectura nueva no se aplica ni se cobra sobre cifras viejas.
    this.leyendo.set(!d.ok);
    if (!d.ok) return 'el saldo';
    return a.ok ? null : 'la lista de anticipos';
  }

  /** Lo aplicado solo se anuncia junto a saldos releídos; si no se pudieron releer, se dice. */
  private async leerYAvisar(hecho: string): Promise<void> {
    const falta = await this.leer();
    this.aviso.set(
      falta ? `${hecho}, pero no se pudo releer ${falta}. No lo apliques de nuevo.` : `${hecho}.`,
    );
  }

  private async estaAplicada(d: DatosDelEnvio): Promise<ResultadoApi<unknown>> {
    const r = await this.api.obtener(d.anticipoId);
    if (!r.ok) return r;
    return r.valor.aplicaciones.some((x) => x.aplicacionId === d.aplicacionId)
      ? r
      : { ok: false, error: { clase: 'no-existe', mensaje: '', recargar: false } };
  }

  private async yaAplicada(): Promise<void> {
    this.aplicacionId = uuidV7();
    await this.leerYAvisar('La aplicación sí quedó registrada: no se aplicó otra vez');
  }

  private async resolver(
    e: Awaited<ReturnType<AplicarAnticipoDialogo['op']['enviar']>>,
  ): Promise<void> {
    if (!e || e.destino === 'por-confirmar') return;
    const r = e.resultado;
    if (r.ok) {
      this.aplicacionId = uuidV7();
      await this.leerYAvisar(`Se aplicó ${this.importe(r.valor.aplicado)} del anticipo`);
      return;
    }
    if (r.error.codigo === 'ven.aplicacion.ya_registrada') {
      await this.yaAplicada();
      return;
    }
    this.error.set(r.error);
    // Rechazado, los saldos y las versiones cambiaron o pueden haber cambiado: se leen de nuevo.
    await this.leer();
  }
}

const aEntrada = (e: EntradaDeAplicacion) => ({
  id: e.aplicacionId,
  dueno: e.dueno,
  clave: e.clave,
  latido: e.latido,
  enviadoEn: e.enviadoEn,
  datos: { aplicacionId: e.aplicacionId, documentoId: e.documentoId, anticipoId: e.anticipoId },
});
