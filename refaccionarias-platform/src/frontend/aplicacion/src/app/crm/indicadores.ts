import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { Router } from '@angular/router';
import {
  CrmServicio,
  PendientesCrmServicio,
  type ErrorDeApi,
  type Indicadores as DatosDeIndicadores,
  type ClienteSinCompra,
  type OportunidadesDeEtapa,
} from '@nucleo/crm';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { tienePermiso } from '@nucleo/sesion/permisos';
import { Aviso, Boton, Campo, EstadoVacio } from '@ui';
import {
  ColumnaTabla,
  FilasServicio,
  InterruptorFilas,
  Tabla,
  recargarAlCambiarTamano,
} from '@ui/pesados';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { fechaCorta } from './etiquetas';
import { diasEntre, esFechaReal, mesDeFecha, mesEnCurso } from './fechas';
import { dinero } from './oportunidad-ficha';
import { PERMISOS_CRM } from './permisos';

/** Máximo del periodo (punto 5, ruta 13): más de eso el servidor responde 422; aquí se avisa antes. */
const DIAS_MAXIMOS = 366;
/** Tamaño de página de «clientes sin compra». */
type Responsable = DatosDeIndicadores['tareas']['porResponsable'][number];

/**
 * Indicadores (SPEC-CRM-001 §6.1, puntos 5 y 10): dos tarjetas (tareas vencidas y conversión de cotizaciones) y la
 * tabla por responsable. Abre en el mes en curso. Las cifras y la conversión vienen ya calculadas y redondeadas por
 * el servidor; `conversion: null` es «sin cierres», nunca un cero. Sin gráficas. Exige `crm.actividad.consultar_todas`.
 */
import { CampoFecha } from '../administracion/compartido/campo-fecha';

@Component({
  selector: 'app-crm-indicadores',
  imports: [CampoFecha, InterruptorFilas, Aviso, Boton, Campo, EstadoVacio, PiePaginacion, Tabla],
  template: `
    <section class="pagina" aria-labelledby="titulo-indicadores">
      <header class="encabezado">
        <h2 id="titulo-indicadores">Indicadores</h2>
      </header>

      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para ver los indicadores">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        <form class="herramientas" novalidate (submit)="aplicar($event)">
          <app-campo-fecha etiqueta="Desde (AAAA-MM-DD)" [(valor)]="desde" [error]="errorDesde()" />
          <app-campo-fecha etiqueta="Hasta (AAAA-MM-DD)" [(valor)]="hasta" [error]="errorHasta()" />
          <ui-campo
            etiqueta="Clientes sin compra en (días; vacío: no se consulta)"
            [(valor)]="dias"
            [error]="errorDias()"
          />
          <button uiBoton type="submit" [disabled]="cargando()">Consultar</button>
        </form>

        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            <button uiBoton type="button" data-reintentar (click)="cargar()">Reintentar</button>
          </ui-aviso>
        } @else if (cargando() && !datos()) {
          <p class="texto" role="status" data-cargando>Cargando indicadores…</p>
        } @else if (datos(); as d) {
          <div class="tarjetas">
            <article class="tarjeta" aria-labelledby="tarjeta-vencidas" data-tarjeta-vencidas>
              <h3 id="tarjeta-vencidas">Tareas vencidas</h3>
              <span class="cifra-grande">{{ d.tareas.vencidas }}</span>
              <span class="texto">De {{ d.tareas.abiertas }} abiertas, al momento.</span>
            </article>
            <article class="tarjeta" aria-labelledby="tarjeta-conversion" data-tarjeta-conversion>
              <h3 id="tarjeta-conversion">Conversión de cotizaciones</h3>
              @for (doc of d.documentos; track doc.tipo) {
                <div data-documento>
                  <strong>{{ doc.titulo }}</strong>
                  <span class="cifra-grande">
                    {{ doc.conversion === null ? 'Sin cierres' : doc.conversion + ' %' }}
                  </span>
                  <span class="texto">
                    {{ doc.convertidas }} convertidas, {{ doc.vencidas }} vencidas,
                    {{ doc.perdidas }} perdidas.
                  </span>
                </div>
              } @empty {
                <span class="texto" data-sin-documentos>No hay cotizaciones que medir.</span>
              }
              <span class="texto"
                >Del {{ fechaCorta(d.periodo.desde) }} al {{ fechaCorta(d.periodo.hasta) }}.</span
              >
            </article>
          </div>
          <div class="contenedor-tabla">
            <ui-tabla
              etiqueta="Tareas por responsable"
              [columnas]="columnas"
              [filas]="d.tareas.porResponsable"
              [claveFila]="claveFila"
              [cargando]="cargando()"
              tituloVacio="No hay tareas abiertas."
              accionVacio=""
            />
          </div>
          <h3 id="titulo-por-etapa">Oportunidades abiertas por etapa</h3>
          <div class="contenedor-tabla" data-por-etapa>
            <ui-tabla
              etiqueta="Oportunidades abiertas por etapa"
              [columnas]="columnasPorEtapa"
              [filas]="d.oportunidadesPorEtapa"
              [claveFila]="claveEtapa"
              [cargando]="cargando()"
              tituloVacio="No hay oportunidades abiertas."
              accionVacio=""
            />
          </div>
          @if (pidioSinCompra()) {
            <h3 id="titulo-sin-compra">Clientes sin compra</h3>
            @if (d.clientesSinCompra; as c) {
              <p class="texto" data-sin-compra-resumen>
                {{ c.total }} clientes sin compra en {{ c.dias }} días o más.
              </p>
              <div class="fila-controles"><ui-interruptor-filas /></div>
              <div class="contenedor-tabla" data-sin-compra>
                <ui-tabla
                  etiqueta="Clientes sin compra"
                  [columnas]="columnasSinCompra"
                  [filas]="c.elementos"
                  [claveFila]="claveCliente"
                  [cargando]="cargando()"
                  tituloVacio="Todos los clientes compraron en ese plazo."
                  accionVacio=""
                />
              </div>
              <app-pie-paginacion
                [pagina]="c.pagina"
                [total]="c.total"
                [tamano]="filas.tamano()"
                [cargando]="cargando()"
                elementos="clientes"
                (ir)="irASinCompra($event)"
              />
            } @else {
              <p class="texto" data-sin-compra-no-disponible>
                No hay un módulo de compras habilitado para medir los clientes sin compra.
              </p>
            }
          }
        }
      }
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', './estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Indicadores {
  private readonly api = inject(CrmServicio);
  private readonly router = inject(Router);
  private readonly sesion = inject(SesionServicio);
  private readonly pendientes = inject(PendientesCrmServicio);

  protected readonly fechaCorta = fechaCorta;
  protected readonly sinPermiso = computed(
    () =>
      this.sesion.permisosListos() &&
      !tienePermiso(this.sesion.permisos(), PERMISOS_CRM.consultarTodas),
  );
  private readonly puedeVer = computed(
    () =>
      this.sesion.permisosListos() &&
      tienePermiso(this.sesion.permisos(), PERMISOS_CRM.consultarTodas),
  );

  private readonly mes = mesEnCurso(new Date());
  protected readonly desde = signal(this.mes.desde);
  protected readonly hasta = signal(this.mes.hasta);
  protected readonly errorDesde = signal<string | null>(null);
  protected readonly errorHasta = signal<string | null>(null);
  /** N de «clientes sin compra»: lo escribe la persona; no hay valor por omisión. */
  protected readonly dias = signal('');
  protected readonly errorDias = signal<string | null>(null);
  protected readonly pidioSinCompra = signal(false);
  protected readonly filas = inject(FilasServicio);
  private paginaSinCompra = 1;
  protected readonly datos = signal<DatosDeIndicadores | null>(null);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  private consulta = 0;

  protected readonly columnas: ColumnaTabla<Responsable>[] = [
    {
      clave: 'responsable',
      encabezado: 'Responsable',
      peso: 3,
      valor: (r) => r.responsable.nombre,
    },
    { clave: 'abiertas', encabezado: 'Abiertas', tipo: 'cifra' },
    { clave: 'vencidas', encabezado: 'Vencidas', tipo: 'cifra' },
  ];
  protected readonly claveFila = (r: Responsable) => r.responsable.id;
  protected readonly columnasPorEtapa: ColumnaTabla<OportunidadesDeEtapa>[] = [
    { clave: 'etapa', encabezado: 'Etapa', peso: 3, valor: (o) => o.etapa.nombre },
    { clave: 'oportunidades', encabezado: 'Oportunidades', tipo: 'cifra' },
  ];
  protected readonly claveEtapa = (o: OportunidadesDeEtapa) => o.etapa.id;
  protected readonly columnasSinCompra: ColumnaTabla<ClienteSinCompra>[] = [
    { clave: 'nombre', encabezado: 'Cliente', peso: 3 },
    {
      clave: 'ultima',
      encabezado: 'Última compra',
      peso: 3,
      tipo: 'codigo',
      valor: (c) =>
        c.ultimaCompra
          ? `${fechaCorta(c.ultimaCompra.fecha)} · ${c.ultimaCompra.folio} · ${dinero(c.ultimaCompra.total, c.ultimaCompra.moneda)}`
          : 'Nunca compró',
    },
  ];
  protected readonly claveCliente = (c: ClienteSinCompra) => c.terceroId;

  constructor() {
    recargarAlCambiarTamano(() => {
      if (!this.pidioSinCompra()) return;
      this.paginaSinCompra = 1;
      void this.cargar();
    });
    effect(() => {
      // Con el cambio de contraseña obligatorio pendiente el servidor niega las consultas (IT-319, IT-326): se espera.
      if (this.puedeVer() && !this.sesion.debeCambiarContrasena())
        untracked(() => void this.iniciar());
    });
  }

  /**
   * Abre en el mes en curso de la sucursal: la fecha la da `GET /crm/pendientes` (`fecha`), no el reloj de la PC. Si no
   * se pudo saber, queda el mes de la PC y la persona puede cambiarlo.
   */
  private async iniciar(): Promise<void> {
    if (!this.pendientes.datos()) await this.pendientes.refrescar();
    const mes = mesDeFecha(this.pendientes.datos()?.fecha ?? '');
    if (mes) {
      this.desde.set(mes.desde);
      this.hasta.set(mes.hasta);
    }
    await this.cargar();
  }

  protected aplicar(evento: Event): void {
    evento.preventDefault();
    this.paginaSinCompra = 1;
    void this.cargar();
  }

  protected irASinCompra(pagina: number): void {
    if (pagina < 1) return;
    this.paginaSinCompra = pagina;
    void this.cargar();
  }

  /** N vacío: no se consulta. Con valor, un entero de 1 en adelante (el servidor pone la cota superior). */
  private validarDias(): number | null | false {
    const t = this.dias().trim();
    this.errorDias.set(null);
    if (t === '') return null;
    if (!/^[1-9]\d{0,5}$/.test(t)) {
      this.errorDias.set('Escriba un número entero de días, de 1 en adelante, sin comas.');
      return false;
    }
    return Number(t);
  }

  private validar(): boolean {
    const d = this.desde().trim();
    const h = this.hasta().trim();
    this.errorDesde.set(esFechaReal(d) ? null : 'Escriba una fecha válida: AAAA-MM-DD.');
    this.errorHasta.set(esFechaReal(h) ? null : 'Escriba una fecha válida: AAAA-MM-DD.');
    if (this.errorDesde() || this.errorHasta()) return false;
    const dias = diasEntre(d, h);
    if (dias < 0) this.errorHasta.set('La fecha final no puede ser anterior a la inicial.');
    else if (dias + 1 > DIAS_MAXIMOS) this.errorHasta.set('El periodo no puede pasar de 366 días.');
    return this.errorHasta() === null;
  }

  protected async cargar(): Promise<void> {
    const n = this.validarDias();
    if (!this.validar() || n === false) return;
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.obtenerIndicadores(
      this.desde().trim(),
      this.hasta().trim(),
      n === null
        ? undefined
        : { dias: n, pagina: this.paginaSinCompra, tamano: this.filas.tamano() },
    );
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (r.ok) {
      this.pidioSinCompra.set(n !== null);
      this.datos.set(r.valor);
    } else {
      // Un error nunca se pinta como ceros: se retiran las cifras viejas.
      this.datos.set(null);
      this.error.set(r.error);
    }
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
