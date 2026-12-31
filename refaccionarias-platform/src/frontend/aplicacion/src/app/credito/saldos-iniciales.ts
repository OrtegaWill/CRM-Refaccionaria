import { DOCUMENT } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  TemplateRef,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { IntentoLogico, SesionServicio, tienePermiso } from '@nucleo';
import { EnvioCongelado, EnvioResuelto } from '@nucleo/comun/envio-congelado';
import { MENSAJE_COMA, importeComoTexto, leerImporte } from '@nucleo/comun/importe';
import type { ErrorDeApi } from '@nucleo/finanzas';
import {
  Aviso,
  Boton,
  Campo,
  EstadoVacio,
  Insignia,
  NotificacionServicio,
  SuperposicionServicio,
} from '@ui';
import { ColumnaTabla, OpcionSelector, Selector } from '@ui/pesados';
import { guardarArchivo } from '../archivos/guardar-archivo';
import { capturaDeLaSesion } from '../inventarios/captura-sesion';
import { esFecha } from '../inventarios/comun-inv';
import { ListaInv } from '../inventarios/lista-inv';
import { mostrarFecha } from '../ter-cat/comun';
import {
  CargaDeSaldos,
  ETIQUETA_DE_CARGA,
  EstadoDeCarga,
  MENSAJE_SOLO_CSV,
  SaldosInicialesServicio,
  importeFin,
} from './comun-fin';
import { PERMISOS_FIN } from './permisos';
import { SaldoInicialDetalle, TONO_DE_CARGA, VistaDeCarga } from './saldo-inicial-detalle';

/** Las columnas de la plantilla (SPEC-FIN-001 §14.4). La plantilla la da el servidor; aquí solo se explican. */
export const COLUMNAS_DE_SALDOS: readonly { nombre: string; descripcion: string }[] = [
  { nombre: 'cliente', descripcion: 'Clave externa del cliente, la misma de la importación.' },
  { nombre: 'tipo', descripcion: '«cargo» (lo que debe) o «favor» (saldo a su favor).' },
  { nombre: 'referencia', descripcion: 'Folio del documento en el sistema anterior, hasta 40.' },
  {
    nombre: 'fecha_documento',
    descripcion: 'AAAA-MM-DD, la original. Obligatoria en cargo; vacía en favor.',
  },
  {
    nombre: 'vence',
    descripcion: 'AAAA-MM-DD, el vencimiento original. Obligatorio en cargo; vacío en favor.',
  },
  {
    nombre: 'saldo',
    descripcion: 'Pendiente a la fecha de corte, mayor que cero, punto decimal, dos decimales.',
  },
  {
    nombre: 'observaciones',
    descripcion: 'Opcional, hasta 200. Sin datos fiscales ni personales.',
  },
];

const ESTADOS: OpcionSelector[] = [
  { valor: '', etiqueta: 'Todas' },
  ...(Object.keys(ETIQUETA_DE_CARGA) as EstadoDeCarga[]).map((e) => ({
    valor: e,
    etiqueta: ETIQUETA_DE_CARGA[e],
  })),
];

interface TotalesDeControl {
  readonly porCobrar?: number;
  readonly aFavor?: number;
  readonly partidasCargo?: number;
  readonly partidasFavor?: number;
}

type Respuesta = Awaited<ReturnType<SaldosInicialesServicio['cargar']>>;

const errorDeImporte = (t: string): string | null =>
  !t.trim() || leerImporte(t) !== null
    ? null
    : t.includes(',')
      ? MENSAJE_COMA
      : 'Escriba un importe con dos decimales como máximo.';
const esCuenta = (t: string) => /^\d{0,9}$/.test(t.trim());
const MENSAJE_CUENTA = 'Escriba un número entero.';

/**
 * Saldos iniciales de cartera (IT-225; SPEC-FIN-001 §14). Asistente: plantilla, fecha de corte, archivo, **simular**,
 * resumen, totales de control y aplicar. Aplicar solo se habilita tras simular el mismo archivo con la misma fecha de
 * corte sin errores (R10) y con los totales del sistema anterior escritos por la persona (R11): nunca se rellenan con la
 * suma del archivo. Los compara el servidor. Aplicar es todo o nada; con la respuesta perdida el envío queda congelado
 * (L27). Debajo, las cargas y su detalle con las reversas.
 */
import { CampoFecha, validarPeriodo } from '../administracion/compartido/campo-fecha';

@Component({
  selector: 'app-saldos-iniciales',
  imports: [
    CampoFecha,
    Aviso,
    Boton,
    Campo,
    EstadoVacio,
    Insignia,
    ListaInv,
    Selector,
    VistaDeCarga,
  ],
  template: `
    @if (sinPermiso()) {
      <ui-estado-vacio variante="error" titulo="No tiene permiso para cargar saldos iniciales">
        <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
      </ui-estado-vacio>
    } @else if (puedeVer()) {
      <section class="pagina" aria-labelledby="titulo-saldos-iniciales">
        <header class="encabezado">
          <h2 id="titulo-saldos-iniciales">Saldos iniciales de cartera</h2>
        </header>
        <p class="texto">
          Se carga lo que los clientes deben o tienen a favor en el sistema anterior, un renglón por
          documento. Primero se simula: no se escribe nada hasta que usted aplica, y se aplica todo
          o nada.
        </p>
        @if (porConfirmar()) {
          <ui-aviso tono="advertencia" data-por-confirmar>
            No sabemos si se aplicó. Reintente: se vuelve a enviar exactamente lo mismo.
            <button
              uiBoton
              type="button"
              data-reintentar
              [disabled]="ocupado()"
              (click)="reintentar()"
            >
              Reintentar
            </button>
          </ui-aviso>
        }
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            @for (d of diferencias(); track d) {
              <span class="ayuda" data-diferencia>{{ d }}</span>
            }
          </ui-aviso>
        }
        <section class="seccion" aria-labelledby="titulo-plantilla-saldos">
          <h3 id="titulo-plantilla-saldos">Plantilla</h3>
          <button
            uiBoton
            type="button"
            data-plantilla
            [disabled]="ocupado()"
            (click)="descargarPlantilla()"
          >
            Descargar plantilla
          </button>
          <p class="texto">
            Solo <strong>.csv</strong> (UTF-8 o Windows-1252), hasta 5,000 filas y 5 MB por archivo.
            No lo guarde como libro de Excel (.xlsx).
          </p>
          <table class="tabla-simple" aria-label="Columnas de la plantilla" data-columnas>
            <thead>
              <tr>
                <th scope="col">Columna</th>
                <th scope="col">Qué lleva</th>
              </tr>
            </thead>
            <tbody>
              @for (c of columnasDePlantilla; track c.nombre) {
                <tr>
                  <th scope="row">
                    <code>{{ c.nombre }}</code>
                  </th>
                  <td>{{ c.descripcion }}</td>
                </tr>
              }
            </tbody>
          </table>
        </section>
        <form class="formulario" novalidate (submit)="simular($event)">
          <app-campo-fecha
            etiqueta="Fecha de corte (AAAA-MM-DD)"
            [valor]="fechaCorte()"
            [error]="errorFecha()"
            [deshabilitado]="bloqueado()"
            (valorChange)="cambiarFecha($event)"
          />
          <label for="archivo-saldos">Archivo de la plantilla (.csv)</label>
          <input
            #selectorDeArchivo
            id="archivo-saldos"
            type="file"
            data-archivo
            accept=".csv,text/csv"
            [disabled]="bloqueado()"
            [attr.aria-describedby]="rechazo() ? 'rechazo-saldos' : null"
            [attr.aria-invalid]="rechazo() ? 'true' : null"
            (change)="elegir($any($event.target).files)"
          />
          @if (rechazo(); as r) {
            <p class="ayuda" id="rechazo-saldos" role="alert" data-rechazo>{{ r }}</p>
          }
          <div class="acciones">
            <button uiBoton type="submit" data-simular [disabled]="!archivo() || bloqueado()">
              Simular
            </button>
          </div>
        </form>
        @if (resultado(); as r) {
          <ui-aviso
            [tono]="
              r.filasConError ? 'advertencia' : r.estado === 'aplicada' ? 'correcto' : 'informacion'
            "
            [titulo]="r.estado === 'aplicada' ? 'Saldos aplicados' : 'Resultado de la simulación'"
            data-resultado
          >
            <p data-resumen>
              {{ r.totalFilas }} filas, {{ r.filasCorrectas }} correctas, {{ r.filasConError }} con
              error, {{ r.filasConAdvertencia }} con advertencia. Por cobrar según el archivo:
              {{ importe(r.importePorCobrar) }} ({{ r.partidasCargo }} cargos). A favor:
              {{ importe(r.importeAFavor) }} ({{ r.partidasFavor }}).
            </p>
          </ui-aviso>
        }
        @if (cargaVisible(); as id) {
          <app-vista-carga [cargaId]="id" />
        }
        @if (simulacion()) {
          <form
            class="formulario"
            novalidate
            aria-labelledby="titulo-totales"
            data-totales-de-control
            (submit)="aplicar($event)"
          >
            <h3 id="titulo-totales">Totales de control</h3>
            <p class="texto">
              Escriba los totales que da el reporte del sistema anterior a la fecha de corte. Deben
              coincidir al centavo con el archivo; los compara el servidor.
            </p>
            <ui-campo
              etiqueta="Total por cobrar del sistema anterior"
              [(valor)]="totalPorCobrar"
              [error]="errorPorCobrar()"
              [deshabilitado]="bloqueado()"
            />
            <ui-campo
              etiqueta="Total a favor del sistema anterior (0 si no hay)"
              [(valor)]="totalAFavor"
              [error]="errorAFavor()"
              [deshabilitado]="bloqueado()"
            />
            <ui-campo
              etiqueta="Número de cargos (si el reporte lo da)"
              [(valor)]="cuentaCargo"
              [error]="errorCuentaCargo()"
              [deshabilitado]="bloqueado()"
            />
            <ui-campo
              etiqueta="Número de saldos a favor (si el reporte lo da)"
              [(valor)]="cuentaFavor"
              [error]="errorCuentaFavor()"
              [deshabilitado]="bloqueado()"
            />
            <div class="acciones">
              <button
                uiBoton
                type="submit"
                variante="primario"
                data-aplicar
                [disabled]="!puedeAplicar() || bloqueado()"
              >
                Aplicar
              </button>
            </div>
          </form>
        } @else if (archivo()) {
          <p class="ayuda" data-ayuda-simulacion>
            Para aplicar, primero simule este archivo con esta fecha de corte, sin errores.
          </p>
        }
      </section>
      <app-lista-inv
        titulo="Cargas de saldos iniciales"
        etiquetaTabla="Cargas de saldos iniciales"
        [columnas]="columnas()"
        [claveFila]="claveFila"
        [consulta]="consulta"
        [revision]="revisionDeLista()"
        tituloVacio="No hay cargas con ese filtro"
        descripcionVacio="Cada simulación y cada aplicación deja su carga."
        varianteVacio="sin-resultados"
        elementos="cargas"
        (activar)="abrir($event)"
      >
        <div filtros class="herramientas">
          <ui-selector
            etiqueta="Estado de la carga"
            [opciones]="estados"
            [(valor)]="filtroEstado"
          />
          <app-campo-fecha
            etiqueta="Desde (AAAA-MM-DD, opcional)"
            [(valor)]="filtroDesde"
            [error]="periodo().desde"
          />
          <app-campo-fecha
            etiqueta="Hasta (AAAA-MM-DD, opcional)"
            [(valor)]="filtroHasta"
            [error]="periodo().hasta"
          />
        </div>
      </app-lista-inv>
      <ng-template #celdaEstado let-c>
        <ui-insignia [tono]="tono(c.estado)" [texto]="etiqueta(c.estado)" />
      </ng-template>
    }
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SaldosIniciales {
  private readonly api = inject(SaldosInicialesServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly documento = inject(DOCUMENT);
  private readonly intentoSimular = new IntentoLogico();
  /** Sin respuesta al aplicar, el envío queda congelado: con otra clave podría intentarse dos veces. */
  private readonly congelado = new EnvioCongelado<null, Respuesta>();
  protected readonly porConfirmar = this.congelado.porConfirmar;
  private readonly selectorDeArchivo = viewChild<ElementRef<HTMLInputElement>>('selectorDeArchivo');
  private readonly lista = viewChild<ListaInv<CargaDeSaldos>>(ListaInv);

  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_FIN.saldoInicial),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly columnasDePlantilla = COLUMNAS_DE_SALDOS;
  protected readonly estados = ESTADOS;
  protected readonly fechaCorte = signal('');
  protected readonly errorFecha = signal<string | null>(null);
  protected readonly archivo = signal<File | null>(null);
  protected readonly rechazo = signal<string | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly bloqueado = computed(() => this.ocupado() || this.porConfirmar());
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly resultado = signal<CargaDeSaldos | null>(null);
  protected readonly cargaVisible = signal<string | null>(null);
  /** La simulación sin errores vigente: se descarta al cambiar el archivo o la fecha de corte. */
  protected readonly simulacion = signal<{
    readonly archivo: File;
    readonly fechaCorte: string;
    readonly huella: string;
  } | null>(null);
  protected readonly totalPorCobrar = signal('');
  protected readonly totalAFavor = signal('');
  protected readonly cuentaCargo = signal('');
  protected readonly cuentaFavor = signal('');
  protected readonly errorPorCobrar = computed(() => errorDeImporte(this.totalPorCobrar()));
  protected readonly errorAFavor = computed(() => errorDeImporte(this.totalAFavor()));
  protected readonly errorCuentaCargo = computed(() =>
    esCuenta(this.cuentaCargo()) ? null : MENSAJE_CUENTA,
  );
  protected readonly errorCuentaFavor = computed(() =>
    esCuenta(this.cuentaFavor()) ? null : MENSAJE_CUENTA,
  );
  protected readonly puedeAplicar = computed(() => {
    const s = this.simulacion();
    return (
      !!s &&
      s.archivo === this.archivo() &&
      s.fechaCorte === this.fechaCorte().trim() &&
      leerImporte(this.totalPorCobrar()) !== null &&
      leerImporte(this.totalAFavor()) !== null &&
      esCuenta(this.cuentaCargo()) &&
      esCuenta(this.cuentaFavor())
    );
  });

  protected readonly filtroEstado = signal<string | null>('');
  protected readonly filtroDesde = signal('');
  protected readonly filtroHasta = signal('');
  /** Diseño 2026-12: una fecha imposible o fuera de orden se dice junto al campo; a medio escribir no filtra. */
  protected readonly periodo = computed(() =>
    validarPeriodo(this.filtroDesde(), this.filtroHasta()),
  );
  private readonly desde = computed(() =>
    this.periodo().valido ? fechaOVacio(this.filtroDesde()) : '',
  );
  private readonly hasta = computed(() =>
    this.periodo().valido ? fechaOVacio(this.filtroHasta()) : '',
  );
  protected readonly revisionDeLista = computed(
    () => `${this.filtroEstado() ?? ''}|${this.desde()}|${this.hasta()}`,
  );
  private readonly celdaEstado =
    viewChild<TemplateRef<{ $implicit: CargaDeSaldos }>>('celdaEstado');
  protected readonly columnas = computed<ColumnaTabla<CargaDeSaldos>[]>(() => [
    { clave: 'creada', encabezado: 'Cargada', valor: (c) => mostrarFecha(c.creadoEn) },
    { clave: 'archivo', encabezado: 'Archivo', valor: (c) => c.nombreArchivo },
    { clave: 'corte', encabezado: 'Corte', valor: (c) => c.fechaCorte },
    { clave: 'estado', encabezado: 'Estado', peso: 2, minimo: 4, plantilla: this.celdaEstado() },
    {
      clave: 'cobrar',
      encabezado: 'Por cobrar',
      tipo: 'cifra',
      valor: (c) => importeFin(c.importePorCobrar),
    },
    {
      clave: 'favor',
      encabezado: 'A favor',
      tipo: 'cifra',
      valor: (c) => importeFin(c.importeAFavor),
    },
    { clave: 'por', encabezado: 'Cargó', valor: (c) => c.creadoPor.nombre },
  ]);
  protected readonly claveFila = (c: CargaDeSaldos) => c.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listar({
      ...p,
      estado: this.filtroEstado() || null,
      desde: this.desde() || null,
      hasta: this.hasta() || null,
    });

  protected importe = importeFin;
  protected etiqueta = (e: EstadoDeCarga) => ETIQUETA_DE_CARGA[e];
  protected tono = (e: EstadoDeCarga) => TONO_DE_CARGA[e];

  constructor() {
    capturaDeLaSesion(
      () => this.porConfirmar(),
      () => {
        this.congelado.descartar();
        this.ocupado.set(false);
        this.vaciar();
        this.fechaCorte.set('');
      },
    );
  }

  /** Lo que el servidor dijo que no cuadra (`calculado` y `esperado`, §14.6), si vienen con esa forma. */
  protected diferencias(): string[] {
    const c = this.error()?.cuerpo;
    const linea = (nombre: string, v: unknown): string | null => {
      if (typeof v !== 'object' || v === null) return null;
      const t = v as TotalesDeControl;
      const partes = [
        typeof t.porCobrar === 'number' ? `por cobrar ${importeFin(t.porCobrar)}` : null,
        typeof t.aFavor === 'number' ? `a favor ${importeFin(t.aFavor)}` : null,
        typeof t.partidasCargo === 'number' ? `${t.partidasCargo} cargos` : null,
        typeof t.partidasFavor === 'number' ? `${t.partidasFavor} saldos a favor` : null,
      ].filter((x) => x !== null);
      return partes.length ? `${nombre}: ${partes.join(', ')}.` : null;
    };
    return [
      linea('Según el archivo', c?.['calculado']),
      linea('Capturado', c?.['esperado']),
    ].filter((x) => x !== null);
  }

  protected async descargarPlantilla(): Promise<void> {
    this.error.set(null);
    const r = await this.api.plantilla();
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    guardarArchivo(r.valor, 'plantilla-saldos-iniciales.csv', this.documento);
  }

  protected elegir(archivos: FileList | null): void {
    const elegido = archivos?.[0] ?? null;
    const rechazado = elegido !== null && !/\.csv$/i.test(elegido.name);
    this.rechazo.set(rechazado ? MENSAJE_SOLO_CSV : null);
    this.archivo.set(rechazado ? null : elegido);
    this.reiniciar();
  }

  protected cambiarFecha(v: string): void {
    this.fechaCorte.set(v);
    this.errorFecha.set(null);
    this.reiniciar();
  }

  private reiniciar(): void {
    this.resultado.set(null);
    this.cargaVisible.set(null);
    this.error.set(null);
    this.simulacion.set(null);
    this.totalPorCobrar.set('');
    this.totalAFavor.set('');
    this.cuentaCargo.set('');
    this.cuentaFavor.set('');
  }

  private vaciar(): void {
    const selector = this.selectorDeArchivo()?.nativeElement;
    if (selector) selector.value = '';
    this.archivo.set(null);
    this.rechazo.set(null);
    this.reiniciar();
  }

  protected async simular(evento: Event): Promise<void> {
    evento.preventDefault();
    const a = this.archivo();
    if (!a || this.bloqueado()) return;
    const fecha = this.fechaCorte().trim();
    this.errorFecha.set(esFecha(fecha) ? null : 'Escriba la fecha de corte como AAAA-MM-DD.');
    if (this.errorFecha()) return;
    this.reiniciar();
    this.ocupado.set(true);
    const huellaDeCaptura = `${a.name}|${a.size}|${a.lastModified}|${fecha}`;
    const r = await this.intentoSimular.ejecutar(huellaDeCaptura, (k) =>
      this.api.cargar({ archivo: a, fechaCorte: fecha }, k),
    );
    this.ocupado.set(false);
    // Mientras se simulaba pudo cambiar lo capturado: esa respuesta ya no dice nada.
    if (this.archivo() !== a || this.fechaCorte().trim() !== fecha) return;
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    const c = r.valor;
    this.resultado.set(c);
    this.cargaVisible.set(c.id);
    if (c.estado === 'simulada' && c.filasConError === 0 && c.huella)
      this.simulacion.set({ archivo: a, fechaCorte: fecha, huella: c.huella });
    this.lista()?.recargar();
  }

  protected async aplicar(evento: Event): Promise<void> {
    evento.preventDefault();
    const s = this.simulacion();
    // Sin simulación sin errores de este archivo y fecha, y sin los totales de control, no sale nada (R10, R11).
    if (!s || !this.puedeAplicar() || this.bloqueado()) return;
    const cargos = this.cuentaCargo().trim();
    const favores = this.cuentaFavor().trim();
    const envio = {
      archivo: s.archivo,
      fechaCorte: s.fechaCorte,
      aplicar: {
        huella: s.huella,
        totalPorCobrar: importeComoTexto(leerImporte(this.totalPorCobrar()) as number),
        totalAFavor: importeComoTexto(leerImporte(this.totalAFavor()) as number),
        ...(cargos ? { partidasCargo: cargos } : {}),
        ...(favores ? { partidasFavor: favores } : {}),
      },
    };
    this.error.set(null);
    this.ocupado.set(true);
    this.resolver(await this.congelado.enviar(null, (k) => this.api.cargar(envio, k)));
  }

  protected async reintentar(): Promise<void> {
    if (this.ocupado() || !this.porConfirmar()) return;
    this.error.set(null);
    this.ocupado.set(true);
    this.resolver(await this.congelado.reintentar());
  }

  private resolver(e: EnvioResuelto<null, Respuesta> | null): void {
    this.ocupado.set(false);
    if (!e || e.destino === 'por-confirmar') return;
    if (!e.resultado.ok) {
      this.fallo(e.resultado.error);
      return;
    }
    const c = e.resultado.valor;
    this.vaciar();
    this.fechaCorte.set('');
    this.resultado.set(c);
    this.cargaVisible.set(c.id);
    this.notificaciones.mostrar('Saldos iniciales aplicados');
    this.lista()?.recargar();
  }

  private fallo(error: ErrorDeApi): void {
    const codigo = error.codigo ?? '';
    if (codigo === 'fin.saldo_inicial.con_errores') {
      // La carga quedó fallida y consultable: se muestra con sus errores y hay que corregir y volver a simular.
      this.simulacion.set(null);
      this.resultado.set(null);
      const id = error.cuerpo?.['cargaId'];
      this.cargaVisible.set(typeof id === 'string' ? id : null);
      this.lista()?.recargar();
    } else if (/simulacion_(requerida|obsoleta)$/.test(codigo)) {
      this.simulacion.set(null);
      this.resultado.set(null);
      this.cargaVisible.set(null);
    }
    this.error.set(error);
  }

  protected async abrir(c: CargaDeSaldos): Promise<void> {
    const ref = this.superposicion.abrirPanel<boolean, { id: string }>(SaldoInicialDetalle, {
      titulo: `Carga ${c.nombreArchivo}`,
      datos: { id: c.id },
      ancho: 'amplio',
    });
    await firstValueFrom(ref.cerrado);
    this.lista()?.recargar();
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}

function fechaOVacio(t: string): string {
  return esFecha(t) ? t.trim() : '';
}
