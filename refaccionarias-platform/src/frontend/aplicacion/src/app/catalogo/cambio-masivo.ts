import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { CapturaServicio, IntentoLogico, formatearMoneda } from '@nucleo';
import type {
  CambioMasivo,
  Clasificacion,
  ErrorDeApi,
  ListaDePrecios,
  RedondeoMasivo,
  RespuestaDeCambioMasivo,
  TipoDeAjuste,
  TipoDeConcepto,
} from '@nucleo/catalogo';
import { CatalogoServicio } from '@nucleo/catalogo';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { OpcionSegmentada, OpcionSelector, Segmentado, Selector } from '@ui/pesados';
import { confirmar } from '../administracion/compartido/confirmacion';
import { capturaDeLaSesion } from '../inventarios/captura-sesion';
import { aDecimalConSigno, aFechaIso } from '../ter-cat/comun';

export interface DatosDeCambioMasivo {
  readonly listas: readonly ListaDePrecios[];
  readonly categorias: readonly Clasificacion[];
  readonly marcas: readonly Clasificacion[];
  readonly listaPrecioId: string | null;
}

type Redondeo = 'ninguno' | RedondeoMasivo;
type Resultado = Awaited<ReturnType<CatalogoServicio['cambioMasivo']>>;

const PREGUNTA_SIN_RESPUESTA = {
  titulo: 'Cambio sin respuesta',
  mensaje:
    'El cambio masivo pudo haberse aplicado. Si cierras, revisa los precios antes de repetirlo: aplicarlo otra vez ' +
    'sumaría el ajuste dos veces. ¿Cerrar?',
  textoConfirmar: 'Cerrar sin confirmar',
  destructiva: true,
} as const;

/**
 * Cambio masivo de precios (IT-024; SPEC-CAT-001 §5.1 y §8, DEC-116 CAT decisión 6): un ajuste por porcentaje o por
 * importe sobre un filtro (categoría, marca o tipo), con redondeo a .00 o a .50. La **simulación previa es
 * obligatoria**: «Aplicar» está apagado hasta que se simula con exactamente los mismos datos, y cualquier cambio
 * posterior de un dato vuelve a exigir la simulación. Aplicar es todo o nada: si el servidor rechaza algo, no
 * se cambia ningún precio. Un `vigenteDesde` futuro lo programa; no puede ser pasado.
 * Con la aplicación en vuelo el panel no se cierra; sin respuesta queda congelada y solo se reintenta igual, con la
 * misma clave: simular sobre los precios nuevos y aplicar sumaría el ajuste dos veces (IT-331, L27).
 * Mientras tanto cuenta como captura: cerrar la sesión o recargar pregunta antes (IT-346, DEC-088 a).
 */
import { CampoFecha } from '../administracion/compartido/campo-fecha';

@Component({
  selector: 'app-cambio-masivo',
  imports: [CampoFecha, Aviso, Boton, Campo, Segmentado, Selector],
  template: `
    <form class="formulario" novalidate (submit)="simular($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      @if (porConfirmar()) {
        <ui-aviso tono="peligro" titulo="Sin respuesta" data-por-confirmar>
          El cambio pudo haberse aplicado. «Reintentar» envía exactamente lo mismo y no lo aplica
          dos veces.
        </ui-aviso>
      }
      <fieldset class="congelable" [disabled]="ocupado() || porConfirmar()">
        <ui-selector
          etiqueta="Lista de precios"
          [opciones]="opcionesListas"
          [buscable]="true"
          [valor]="listaPrecioId()"
          (valorChange)="editar(listaPrecioId, $event)"
          [error]="errores()['lista'] ?? null"
        />
        <fieldset class="seccion">
          <legend class="titulo-seccion">Qué conceptos alcanza</legend>
          <ui-selector
            etiqueta="Categoría"
            marcador="Cualquiera"
            [opciones]="opcionesCategorias"
            [buscable]="true"
            [valor]="categoriaId()"
            (valorChange)="editar(categoriaId, $event)"
          />
          <ui-selector
            etiqueta="Marca"
            marcador="Cualquiera"
            [opciones]="opcionesMarcas"
            [buscable]="true"
            [valor]="marcaId()"
            (valorChange)="editar(marcaId, $event)"
          />
          <ui-selector
            etiqueta="Tipo"
            marcador="Cualquiera"
            [opciones]="opcionesTipo"
            [valor]="tipoConcepto()"
            (valorChange)="editar(tipoConcepto, $event)"
            [error]="errores()['alcance'] ?? null"
          />
        </fieldset>
        <fieldset class="seccion">
          <legend class="titulo-seccion">Ajuste</legend>
          <ui-segmentado
            etiqueta="Tipo de ajuste"
            [opciones]="tiposAjuste"
            [valor]="tipoAjuste()"
            (valorChange)="editar(tipoAjuste, $event ?? 'porcentaje')"
          />
          <ui-campo
            [etiqueta]="
              tipoAjuste() === 'porcentaje'
                ? 'Porcentaje (negativo baja el precio)'
                : 'Importe (negativo baja el precio)'
            "
            [valor]="valor()"
            (valorChange)="editar(valor, $event)"
            [error]="errores()['valor'] ?? null"
          />
          <ui-segmentado
            etiqueta="Redondeo"
            [opciones]="redondeos"
            [valor]="redondeo()"
            (valorChange)="editar(redondeo, $event ?? 'ninguno')"
          />
        </fieldset>
        <app-campo-fecha
          etiqueta="Vigente desde (AAAA-MM-DD, vacío: desde ahora)"
          [valor]="vigenteDesde()"
          (valorChange)="editar(vigenteDesde, $event)"
          [error]="errores()['fecha'] ?? null"
        />
        <ui-campo
          etiqueta="Motivo"
          [valor]="motivo()"
          (valorChange)="editar(motivo, $event)"
          [error]="errores()['motivo'] ?? null"
        />
      </fieldset>

      @if (resultado(); as r) {
        <ui-aviso
          [tono]="aplicado() ? 'correcto' : 'informacion'"
          [titulo]="aplicado() ? 'Cambio aplicado' : 'Resultado de la simulación'"
          data-resultado
        >
          <p data-resumen>
            {{ aplicado() ? 'Se cambiaron' : 'Se cambiarían' }} {{ r.cambiados }} precios;
            {{ r.omitidos.length }} omitidos.
          </p>
          @if (r.previsualizacion?.length) {
            <table class="tabla-simple" aria-label="Precios que cambiarían">
              <thead>
                <tr>
                  <th scope="col">Código</th>
                  <th scope="col" class="cifra">Actual</th>
                  <th scope="col" class="cifra">Nuevo</th>
                </tr>
              </thead>
              <tbody>
                @for (p of r.previsualizacion; track p.conceptoId) {
                  <tr>
                    <td>{{ p.codigo }}</td>
                    <td class="cifra">{{ dinero(p.importeActual) }}</td>
                    <td class="cifra">{{ dinero(p.importeNuevo) }}</td>
                  </tr>
                }
              </tbody>
            </table>
          }
          @for (o of r.omitidos; track o.conceptoId) {
            <p data-omitido>
              {{ o.codigo }}: omitido ({{
                o.motivo === 'sin_precio' ? 'no tiene precio abierto en esa lista' : o.motivo
              }}).
            </p>
          }
          @for (a of r.advertencias; track a.conceptoId) {
            <p data-advertencia>{{ a.codigo }}: {{ a.mensaje }}</p>
          }
        </ui-aviso>
      }

      <div class="acciones">
        <button
          uiBoton
          type="button"
          variante="fantasma"
          [disabled]="ocupado()"
          (click)="ref.intentarCerrar(aplicado())"
        >
          {{ aplicado() ? 'Cerrar' : 'Cancelar' }}
        </button>
        @if (!aplicado()) {
          <button uiBoton type="submit" data-simular [disabled]="ocupado() || porConfirmar()">
            Simular
          </button>
          <button
            uiBoton
            type="button"
            variante="primario"
            data-aplicar
            [disabled]="!puedeAplicar() || ocupado()"
            (click)="aplicar()"
          >
            {{ porConfirmar() ? 'Reintentar' : 'Aplicar' }}
          </button>
        }
      </div>
      @if (!aplicado() && !puedeAplicar()) {
        <p class="ayuda" data-ayuda-simulacion>
          Para aplicar, primero simula con estos mismos datos.
        </p>
      }
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  styles: '.congelable { display: contents; }',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CambioMasivoPanel {
  private readonly api = inject(CatalogoServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeCambioMasivo;
  private readonly intentoSimular = new IntentoLogico();
  /** La aplicación sin respuesta: se reenvía tal cual, con su clave. */
  private readonly envio = new EnvioCongelado<null, Resultado>();
  protected readonly porConfirmar = this.envio.porConfirmar;
  /** El primer envío de la aplicación va en el aire: todavía no está por confirmar, pero cerrar lo perdería igual. */
  private aplicando = false;

  constructor() {
    const sinRespuesta = () => this.aplicando || this.porConfirmar();
    capturaDeLaSesion(sinRespuesta, () => this.envio.descartar());
    inject(DestroyRef).onDestroy(inject(CapturaServicio).registrarEnvioSinRespuesta(sinRespuesta));
    const superposicion = inject(SuperposicionServicio);
    this.ref.guardia = () => {
      if (this.ocupado()) return false;
      return this.porConfirmar() ? confirmar(superposicion, PREGUNTA_SIN_RESPUESTA) : true;
    };
  }

  protected readonly opcionesListas: OpcionSelector[] = this.datos.listas
    .filter((l) => l.activa)
    .map((l) => ({ valor: l.id, etiqueta: l.nombre }));
  protected readonly opcionesCategorias: OpcionSelector[] = this.datos.categorias
    .filter((c) => c.activo)
    .map((c) => ({ valor: c.id, etiqueta: c.nombre }));
  protected readonly opcionesMarcas: OpcionSelector[] = this.datos.marcas
    .filter((c) => c.activo)
    .map((c) => ({ valor: c.id, etiqueta: c.nombre }));
  protected readonly opcionesTipo: OpcionSelector<TipoDeConcepto>[] = [
    { valor: 'producto', etiqueta: 'Productos' },
    { valor: 'servicio', etiqueta: 'Servicios' },
    { valor: 'concepto', etiqueta: 'Conceptos' },
  ];
  protected readonly tiposAjuste: OpcionSegmentada<TipoDeAjuste>[] = [
    { valor: 'porcentaje', etiqueta: 'Porcentaje' },
    { valor: 'importe', etiqueta: 'Importe' },
  ];
  protected readonly redondeos: OpcionSegmentada<Redondeo>[] = [
    { valor: 'ninguno', etiqueta: 'Centavos' },
    { valor: '0.00', etiqueta: 'A .00' },
    { valor: '0.50', etiqueta: 'A .50' },
  ];

  protected readonly listaPrecioId = signal<string | null>(this.datos.listaPrecioId);
  protected readonly categoriaId = signal<string | null>(null);
  protected readonly marcaId = signal<string | null>(null);
  protected readonly tipoConcepto = signal<TipoDeConcepto | null>(null);
  protected readonly tipoAjuste = signal<TipoDeAjuste>('porcentaje');
  protected readonly valor = signal('');
  protected readonly redondeo = signal<Redondeo>('ninguno');
  protected readonly vigenteDesde = signal('');
  protected readonly motivo = signal('');

  protected readonly errores = signal<Record<string, string>>({});
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly resultado = signal<RespuestaDeCambioMasivo | null>(null);
  protected readonly aplicado = signal(false);
  /** Los datos exactos con los que se simuló; `null` si no se ha simulado o ya cambiaron. */
  private readonly simulado = signal<string | null>(null);
  /** La huella que el servidor dio al simular; aplicar la devuelve. */
  private huellaServidor: string | null = null;
  private readonly huella = computed(() => JSON.stringify(this.armarSinValidar()));
  protected readonly puedeAplicar = computed(
    () => this.simulado() !== null && this.simulado() === this.huella(),
  );

  protected dinero = (n: number) => formatearMoneda(n);

  /** Cambia un dato: la simulación anterior ya no vale para lo que se va a aplicar. */
  protected editar<T>(campo: { set(v: T): void }, valor: T): void {
    campo.set(valor);
    this.resultado.set(null);
    this.simulado.set(null);
    this.huellaServidor = null;
  }

  private armarSinValidar(): unknown {
    return [
      this.listaPrecioId(),
      this.categoriaId(),
      this.marcaId(),
      this.tipoConcepto(),
      this.tipoAjuste(),
      this.valor().trim(),
      this.redondeo(),
      this.vigenteDesde().trim(),
      this.motivo().trim(),
    ];
  }

  /** Valida y arma el cuerpo sin la bandera de simulación; `null` si algo no es válido. */
  private armar(): Omit<CambioMasivo, 'simular'> | null {
    const e: Record<string, string> = {};
    if (!this.listaPrecioId()) e['lista'] = 'Elige la lista.';
    if (!this.categoriaId() && !this.marcaId() && !this.tipoConcepto())
      e['alcance'] = 'Elige al menos un criterio: categoría, marca o tipo.';
    const v = aDecimalConSigno(this.valor());
    if (v === null || v === 0) e['valor'] = 'Escribe el valor del ajuste.';
    const desde =
      this.vigenteDesde().trim() === '' ? undefined : (aFechaIso(this.vigenteDesde()) ?? 'mal');
    if (desde === 'mal') e['fecha'] = 'Usa AAAA-MM-DD o AAAA-MM-DD HH:mm.';
    if (!this.motivo().trim()) e['motivo'] = 'Escribe el motivo.';
    this.errores.set(e);
    if (Object.keys(e).length) return null;
    return {
      listaPrecioId: this.listaPrecioId() as string,
      alcance: {
        ...(this.categoriaId() ? { categoriaId: this.categoriaId() as string } : {}),
        ...(this.marcaId() ? { marcaId: this.marcaId() as string } : {}),
        ...(this.tipoConcepto() ? { tipo: this.tipoConcepto() as TipoDeConcepto } : {}),
      },
      ajuste: {
        tipo: this.tipoAjuste(),
        valor: v as number,
        ...(this.redondeo() !== 'ninguno' ? { redondeo: this.redondeo() as RedondeoMasivo } : {}),
      },
      ...(desde ? { vigenteDesde: desde } : {}),
      motivo: this.motivo().trim(),
    };
  }

  protected async simular(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado() || this.porConfirmar()) return;
    this.error.set(null);
    const base = this.armar();
    if (!base) return;
    const cuerpo: CambioMasivo = { ...base, simular: true };
    this.ocupado.set(true);
    const r = await this.intentoSimular.ejecutar(cuerpo, (k) => this.api.cambioMasivo(cuerpo, k));
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      this.simulado.set(null);
      return;
    }
    this.resultado.set(r.valor);
    this.huellaServidor = r.valor.huella ?? null;
    this.simulado.set(this.huella());
  }

  protected async aplicar(): Promise<void> {
    if (this.ocupado()) return;
    let envio: () => ReturnType<EnvioCongelado<null, Resultado>['enviar']>;
    if (this.porConfirmar()) {
      envio = () => this.envio.reintentar();
    } else {
      // La simulación previa es obligatoria: sin ella con estos mismos datos no se envía nada.
      if (!this.puedeAplicar()) return;
      const base = this.armar();
      if (!base) return;
      const cuerpo: CambioMasivo = {
        ...base,
        simular: false,
        ...(this.huellaServidor ? { huella: this.huellaServidor } : {}),
      };
      envio = () => this.envio.enviar(null, (k) => this.api.cambioMasivo(cuerpo, k));
    }
    this.error.set(null);
    this.ocupado.set(true);
    this.aplicando = true;
    const resuelto = await envio();
    this.aplicando = false;
    this.ocupado.set(false);
    if (!resuelto) return;
    const r = resuelto.resultado;
    if (!r.ok) {
      this.error.set(r.error);
      // Sin huella o con datos distintos a los simulados: hay que simular otra vez.
      if (/simulacion_(requerida|obsoleta)$/.test(r.error.codigo ?? '')) {
        this.simulado.set(null);
        this.huellaServidor = null;
      }
      return;
    }
    this.resultado.set(r.valor);
    this.aplicado.set(true);
    this.notificaciones.mostrar('Cambio masivo aplicado');
  }
}
