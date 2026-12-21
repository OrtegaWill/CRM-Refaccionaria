import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { formatearFechaHora } from '@nucleo/formato/formato';
import { Boton } from '@ui/boton/boton';
import { EstadoVacio } from '@ui/estado-vacio/estado-vacio';
import { Esqueleto } from '@ui/esqueleto/esqueleto';
import { AuditoriaServicio } from '../auditoria.servicio';
import {
  CODIGO_AUDITORIA_NO_EXISTE,
  CODIGO_AUDITORIA_SIN_PERMISO,
  DIAS_MAXIMOS_DE_AUDITORIA,
  MENSAJE_AUDITORIA_FECHA,
  MENSAJE_AUDITORIA_HASTA,
  MENSAJE_AUDITORIA_NO_EXISTE,
  MENSAJE_AUDITORIA_RANGO,
  MENSAJE_AUDITORIA_SIN_PERMISO,
  MENSAJE_AUDITORIA_USUARIO,
  TAMANO_DE_AUDITORIA,
  TEXTO_VALOR_OCULTO,
  VALOR_OCULTO,
} from '../auditoria.tipos';
import type { EntradaDeAuditoria } from '../auditoria.tipos';
import { OrganizacionServicio } from '../organizacion.servicio';
import type { Empresa, Sucursal } from '../organizacion.tipos';
import { ESTILOS_PORTAL } from './estilos';

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const DIA_EN_MS = 86_400_000;
/** Orden de los campos para llevar el foco al primero con error. */
const ORDEN = [
  'empresaId',
  'desde',
  'hasta',
  'sucursalId',
  'usuarioId',
  'entidad',
  'entidadId',
  'accion',
];

function aTexto(fecha: Date): string {
  const dos = (n: number) => String(n).padStart(2, '0');
  return `${fecha.getFullYear()}-${dos(fecha.getMonth() + 1)}-${dos(fecha.getDate())}`;
}

/** Días de calendario entre dos `AAAA-MM-DD`, sin depender de la zona ni del horario de verano. */
function diasEntre(desde: string, hasta: string): number {
  const [a, b] = [desde, hasta].map((t) => {
    const [y, m, d] = t.split('-').map(Number);
    return Date.UTC(y, m - 1, d);
  });
  return Math.round((b - a) / DIA_EN_MS);
}

/**
 * Auditoría del portal (SPEC-SYN-003 §6 y §8.6; IT-742), solo lectura: filtros, tabla paginada de 50 y detalle de valores
 * anteriores y nuevos. Todo valor se pinta como texto (nunca `innerHTML`). El servidor aplica alcance, permiso y campos
 * reservados; `"[oculto]"` se dice «Oculto (sin permiso)».
 */
@Component({
  selector: 'app-portal-auditoria',
  imports: [Boton, EstadoVacio, Esqueleto],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [
    ESTILOS_PORTAL,
    `
      .tarjeta {
        max-width: 72rem;
      }
      h2,
      p,
      dd {
        margin: 0;
      }
      .filtros {
        display: grid;
        grid-template-columns: repeat(auto-fit, minmax(14rem, 1fr));
        gap: var(--space-3);
      }
      .campo {
        display: flex;
        flex-direction: column;
        gap: var(--space-1);
      }
      select,
      input {
        min-height: 2.75rem;
        padding: var(--space-2);
        border: 1px solid var(--border);
        border-radius: var(--radius-md);
        background: inherit;
        color: inherit;
        font: inherit;
      }
      .error-campo {
        color: var(--danger, inherit);
      }
      .tabla {
        overflow-x: auto;
      }
      table {
        width: 100%;
        border-collapse: collapse;
      }
      th,
      td {
        padding: var(--space-2);
        border-bottom: 1px solid var(--border);
        text-align: left;
        overflow-wrap: anywhere;
      }
      .pie {
        display: flex;
        flex-wrap: wrap;
        align-items: center;
        gap: var(--space-3);
      }
      .panel {
        display: flex;
        flex-direction: column;
        gap: var(--space-3);
        padding: var(--space-4);
        border: 1px solid var(--border);
        border-radius: var(--radius-md);
      }
      pre {
        margin: 0;
        white-space: pre-wrap;
        overflow-wrap: anywhere;
        font-family: var(--font-mono);
      }
      .panel h2:focus-visible {
        outline: 2px solid var(--focus-ring, currentColor);
        outline-offset: 2px;
      }
    `,
  ],
  template: `
    <section class="tarjeta" aria-labelledby="portal-auditoria">
      <h1 id="portal-auditoria">Auditoría</h1>
      <form class="filtros" novalidate (submit)="consultar($event)">
        @if (empresas().length > 1) {
          <div class="campo">
            <label for="aud-empresaId">Empresa</label>
            <select
              id="aud-empresaId"
              data-campo="empresaId"
              [attr.aria-invalid]="errores()['empresaId'] ? 'true' : null"
              [attr.aria-describedby]="errores()['empresaId'] ? 'aud-empresaId-error' : null"
              (change)="elegirEmpresa($event)"
            >
              <option value="" [selected]="!empresa()">Elija una empresa</option>
              @for (e of empresas(); track e.id) {
                <option [value]="e.id" [selected]="e.id === empresa()">{{ e.razonSocial }}</option>
              }
            </select>
            @if (errores()['empresaId']; as t) {
              <span id="aud-empresaId-error" class="error-campo" role="alert">{{ t }}</span>
            }
          </div>
        }
        <div class="campo">
          <label for="aud-sucursalId">Sucursal</label>
          <select
            id="aud-sucursalId"
            data-campo="sucursalId"
            [attr.aria-invalid]="errores()['sucursalId'] ? 'true' : null"
            [attr.aria-describedby]="errores()['sucursalId'] ? 'aud-sucursalId-error' : null"
            (change)="sucursal.set(valor($event))"
          >
            <option value="" [selected]="!sucursal()">Todas las sucursales</option>
            @for (s of sucursales(); track s.id) {
              <option [value]="s.id" [selected]="s.id === sucursal()">{{ s.nombre }}</option>
            }
          </select>
          @if (errores()['sucursalId']; as t) {
            <span id="aud-sucursalId-error" class="error-campo" role="alert">{{ t }}</span>
          }
        </div>
        <div class="campo">
          <label for="aud-desde">Desde</label>
          <input
            id="aud-desde"
            data-campo="desde"
            type="date"
            [value]="desde()"
            [attr.aria-invalid]="errores()['desde'] ? 'true' : null"
            [attr.aria-describedby]="errores()['desde'] ? 'aud-desde-error' : null"
            (input)="desde.set(valor($event))"
          />
          @if (errores()['desde']; as t) {
            <span id="aud-desde-error" class="error-campo" role="alert">{{ t }}</span>
          }
        </div>
        <div class="campo">
          <label for="aud-hasta">Hasta</label>
          <input
            id="aud-hasta"
            data-campo="hasta"
            type="date"
            [value]="hasta()"
            [attr.aria-invalid]="errores()['hasta'] ? 'true' : null"
            [attr.aria-describedby]="errores()['hasta'] ? 'aud-hasta-error' : null"
            (input)="hasta.set(valor($event))"
          />
          @if (errores()['hasta']; as t) {
            <span id="aud-hasta-error" class="error-campo" role="alert">{{ t }}</span>
          }
        </div>
        <div class="campo">
          <label for="aud-usuarioId">Identificador del usuario</label>
          <input
            id="aud-usuarioId"
            data-campo="usuarioId"
            type="text"
            autocomplete="off"
            [value]="usuario()"
            [attr.aria-invalid]="errores()['usuarioId'] ? 'true' : null"
            [attr.aria-describedby]="errores()['usuarioId'] ? 'aud-usuarioId-error' : null"
            (input)="usuario.set(valor($event))"
          />
          @if (errores()['usuarioId']; as t) {
            <span id="aud-usuarioId-error" class="error-campo" role="alert">{{ t }}</span>
          }
        </div>
        <div class="campo">
          <label for="aud-accion">Acción</label>
          <input
            id="aud-accion"
            data-campo="accion"
            type="text"
            autocomplete="off"
            [value]="accion()"
            [attr.aria-invalid]="errores()['accion'] ? 'true' : null"
            [attr.aria-describedby]="errores()['accion'] ? 'aud-accion-error' : null"
            (input)="accion.set(valor($event))"
          />
          @if (errores()['accion']; as t) {
            <span id="aud-accion-error" class="error-campo" role="alert">{{ t }}</span>
          }
        </div>
        <div class="campo">
          <label for="aud-entidad">Entidad</label>
          <input
            id="aud-entidad"
            data-campo="entidad"
            type="text"
            autocomplete="off"
            [value]="entidad()"
            [attr.aria-invalid]="errores()['entidad'] ? 'true' : null"
            [attr.aria-describedby]="errores()['entidad'] ? 'aud-entidad-error' : null"
            (input)="entidad.set(valor($event))"
          />
          @if (errores()['entidad']; as t) {
            <span id="aud-entidad-error" class="error-campo" role="alert">{{ t }}</span>
          }
        </div>
        <div class="campo">
          <label for="aud-entidadId">Identificador de la entidad</label>
          <input
            id="aud-entidadId"
            data-campo="entidadId"
            type="text"
            autocomplete="off"
            [value]="entidadId()"
            [attr.aria-invalid]="errores()['entidadId'] ? 'true' : null"
            [attr.aria-describedby]="errores()['entidadId'] ? 'aud-entidadId-error' : null"
            (input)="entidadId.set(valor($event))"
          />
          @if (errores()['entidadId']; as t) {
            <span id="aud-entidadId-error" class="error-campo" role="alert">{{ t }}</span>
          }
        </div>
        <div class="acciones">
          <button uiBoton type="submit" data-consultar>Consultar</button>
        </div>
      </form>

      @if (cargando()) {
        <ui-esqueleto texto="Cargando la auditoría" />
      } @else if (error(); as texto) {
        <ui-estado-vacio
          variante="error"
          titulo="No se pudo consultar la auditoría"
          [descripcion]="texto"
          data-error-seccion
        >
          <button uiBoton accion type="button" data-de-nuevo (click)="consultarDeNuevo()">
            Consultar
          </button>
        </ui-estado-vacio>
      } @else if (!consultada()) {
        <ui-estado-vacio titulo="Elija los filtros y consulte la auditoría">
          <button uiBoton accion type="button" data-de-nuevo (click)="consultarDeNuevo()">
            Consultar
          </button>
        </ui-estado-vacio>
      } @else if (entradas().length === 0) {
        <ui-estado-vacio titulo="No hay registros en ese rango">
          <button uiBoton accion type="button" data-de-nuevo (click)="consultarDeNuevo()">
            Consultar
          </button>
        </ui-estado-vacio>
      } @else {
        <div class="tabla">
          <table aria-label="Bitácora de auditoría">
            <thead>
              <tr>
                <th scope="col">Fecha y hora (hora de este equipo)</th>
                <th scope="col">Usuario</th>
                <th scope="col">Sucursal</th>
                <th scope="col">Entidad</th>
                <th scope="col">Acción</th>
                <th scope="col">Detalle</th>
              </tr>
            </thead>
            <tbody>
              @for (e of entradas(); track e.id) {
                <tr data-entrada [attr.data-id]="e.id">
                  <td>{{ fecha(e.creadoEn) }}</td>
                  <td>{{ e.usuario?.nombre ?? e.usuario?.id ?? 'sin usuario' }}</td>
                  <td>{{ nombreSucursal(e.sucursalId) }}</td>
                  <td>{{ e.entidad }}</td>
                  <td>{{ e.accion }}</td>
                  <td>
                    <button
                      uiBoton
                      type="button"
                      variante="fantasma"
                      data-detalle
                      [attr.aria-label]="'Ver detalle de ' + e.accion + ' en ' + e.entidad"
                      (click)="abrir(e)"
                    >
                      Ver detalle
                    </button>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        <nav class="pie" aria-label="Paginación de la auditoría">
          <button
            uiBoton
            type="button"
            variante="fantasma"
            data-anterior
            [attr.aria-disabled]="pagina() <= 1"
            (click)="ir(pagina() - 1)"
          >
            Anterior
          </button>
          <span aria-live="polite" data-conteo>{{ pagina() }} de {{ paginas() }}</span>
          <button
            uiBoton
            type="button"
            variante="fantasma"
            data-siguiente
            [attr.aria-disabled]="pagina() >= paginas()"
            (click)="ir(pagina() + 1)"
          >
            Siguiente
          </button>
          <span data-total>{{ total() }} en total</span>
        </nav>
      }

      @if (seleccion(); as s) {
        <section
          class="panel"
          data-panel
          aria-labelledby="aud-detalle"
          tabindex="-1"
          (keydown.escape)="cerrar()"
        >
          <h2 id="aud-detalle" tabindex="-1" data-titulo-panel>
            Detalle de {{ s.accion }} en {{ s.entidad }}
          </h2>
          <dl>
            <dt>Identificador de la entidad</dt>
            <dd>{{ s.entidadId ?? 'sin identificador' }}</dd>
            <dt>Valores anteriores</dt>
            <dd>
              <pre data-anteriores>{{ texto(s.valoresAnteriores) }}</pre>
            </dd>
            <dt>Valores nuevos</dt>
            <dd>
              <pre data-nuevos>{{ texto(s.valoresNuevos) }}</pre>
            </dd>
          </dl>
          <div class="acciones">
            <button uiBoton type="button" variante="fantasma" data-cerrar (click)="cerrar()">
              Cerrar detalle
            </button>
          </div>
        </section>
      }
    </section>
  `,
})
export class AuditoriaDelPortal {
  private readonly servicio = inject(AuditoriaServicio);
  private readonly org = inject(OrganizacionServicio);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly fecha = formatearFechaHora;

  protected readonly empresas = signal<readonly Empresa[]>([]);
  protected readonly sucursales = signal<readonly Sucursal[]>([]);
  protected readonly empresa = signal('');
  protected readonly sucursal = signal('');
  protected readonly desde = signal(aTexto(new Date(Date.now() - 7 * DIA_EN_MS)));
  protected readonly hasta = signal(aTexto(new Date()));
  protected readonly usuario = signal('');
  protected readonly accion = signal('');
  protected readonly entidad = signal('');
  protected readonly entidadId = signal('');
  protected readonly errores = signal<Readonly<Record<string, string>>>({});

  protected readonly entradas = signal<readonly EntradaDeAuditoria[]>([]);
  protected readonly cargando = signal(false);
  protected readonly consultada = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  protected readonly paginas = computed(() =>
    Math.max(1, Math.ceil(this.total() / TAMANO_DE_AUDITORIA)),
  );
  protected readonly seleccion = signal<EntradaDeAuditoria | null>(null);

  /** Solo la respuesta de la última lectura pedida se aplica. */
  private lectura = 0;
  private focoPrevio: string | null = null;

  constructor() {
    void this.iniciar();
  }

  protected valor(evento: Event): string {
    return (evento.target as HTMLInputElement | HTMLSelectElement).value;
  }

  protected nombreSucursal(id: string | null): string {
    if (!id) return 'sin sucursal';
    return this.sucursales().find((s) => s.id === id)?.nombre ?? id;
  }

  /** Un valor reservado se dice sin permiso; todo se pinta como texto, nunca como HTML. */
  protected texto(v: unknown): string {
    if (v === null || v === undefined || v === '') return 'sin valor';
    if (v === VALOR_OCULTO) return TEXTO_VALOR_OCULTO;
    if (typeof v === 'string') {
      try {
        const objeto: unknown = JSON.parse(v);
        if (objeto && typeof objeto === 'object') return this.texto(objeto);
      } catch {
        /* texto plano */
      }
      return v;
    }
    if (typeof v === 'object')
      return Object.entries(v as Record<string, unknown>)
        .map(([k, x]) => `${k}: ${this.texto(x)}`)
        .join('\n');
    return String(v);
  }

  private async iniciar(): Promise<void> {
    const r = await this.org.empresas();
    if (r.ok) this.empresas.set(r.valor);
    // Con una sola empresa el servidor la toma; con varias se espera a que se elija (DEC-265).
    if (!r.ok || r.valor.length <= 1) {
      await this.cargarSucursales();
      await this.cargar();
    }
  }

  private async cargarSucursales(): Promise<void> {
    const r = await this.org.sucursales(this.empresa() || null);
    this.sucursales.set(r.ok ? r.valor : []);
  }

  protected async elegirEmpresa(evento: Event): Promise<void> {
    this.empresa.set(this.valor(evento));
    this.sucursal.set('');
    await this.cargarSucursales();
  }

  protected consultar(evento: Event): void {
    evento.preventDefault();
    this.pagina.set(1);
    void this.cargar();
  }

  /** El botón del estado vacío desaparece al cargar: el foco pasa antes a «Consultar». */
  protected consultarDeNuevo(): void {
    this.anfitrion.nativeElement.querySelector<HTMLElement>('[data-consultar]')?.focus();
    this.pagina.set(1);
    void this.cargar();
  }

  protected ir(pagina: number): void {
    if (pagina < 1 || pagina > this.paginas() || pagina === this.pagina()) return;
    this.pagina.set(pagina);
    void this.cargar();
  }

  /** Las reglas del rango y del usuario se dicen en el campo, sin llamar al servidor. */
  private validar(): Record<string, string> {
    const e: Record<string, string> = {};
    const [d, h] = [this.desde(), this.hasta()];
    if (!d) e['desde'] = MENSAJE_AUDITORIA_FECHA;
    if (!h) e['hasta'] = MENSAJE_AUDITORIA_FECHA;
    if (d && h) {
      const dias = diasEntre(d, h);
      if (dias < 0) e['hasta'] = MENSAJE_AUDITORIA_HASTA;
      else if (dias + 1 > DIAS_MAXIMOS_DE_AUDITORIA) e['hasta'] = MENSAJE_AUDITORIA_RANGO;
    }
    const u = this.usuario().trim();
    if (u && !GUID.test(u)) e['usuarioId'] = MENSAJE_AUDITORIA_USUARIO;
    return e;
  }

  protected async cargar(): Promise<void> {
    const invalidos = this.validar();
    this.errores.set(invalidos);
    if (Object.keys(invalidos).length) {
      this.enfocarPrimerError(invalidos);
      return;
    }
    const lectura = ++this.lectura;
    this.cerrar(false);
    this.cargando.set(true);
    const r = await this.servicio.listar({
      empresaId: this.empresa(),
      sucursalId: this.sucursal(),
      desde: new Date(`${this.desde()}T00:00:00`).toISOString(),
      hasta: new Date(`${this.hasta()}T23:59:59.999`).toISOString(),
      usuarioId: this.usuario().trim(),
      entidad: this.entidad().trim(),
      entidadId: this.entidadId().trim(),
      accion: this.accion().trim(),
      pagina: this.pagina(),
      tamano: TAMANO_DE_AUDITORIA,
    });
    if (lectura !== this.lectura) return;
    this.cargando.set(false);
    this.consultada.set(true);
    if (r.ok) {
      this.error.set(null);
      this.entradas.set(r.valor.datos);
      this.total.set(r.valor.total);
      return;
    }
    this.entradas.set([]);
    this.total.set(0);
    const { estado, codigo, campos, mensaje } = r.error;
    if (estado === 422 && campos) {
      this.error.set(null);
      this.errores.set(campos);
      this.enfocarPrimerError(campos);
    } else if (codigo === CODIGO_AUDITORIA_SIN_PERMISO || estado === 403) {
      this.error.set(MENSAJE_AUDITORIA_SIN_PERMISO);
    } else if (codigo === CODIGO_AUDITORIA_NO_EXISTE || estado === 404) {
      this.error.set(MENSAJE_AUDITORIA_NO_EXISTE);
    } else {
      this.error.set(mensaje);
    }
  }

  private enfocarPrimerError(campos: Readonly<Record<string, string>>): void {
    const primero = ORDEN.find((c) => campos[c]) ?? Object.keys(campos)[0];
    setTimeout(() =>
      this.anfitrion.nativeElement.querySelector<HTMLElement>(`[data-campo="${primero}"]`)?.focus(),
    );
  }

  protected abrir(entrada: EntradaDeAuditoria): void {
    this.focoPrevio = entrada.id;
    this.seleccion.set(entrada);
    setTimeout(() =>
      this.anfitrion.nativeElement.querySelector<HTMLElement>('[data-titulo-panel]')?.focus(),
    );
  }

  /** Cierra el panel; con `devolverFoco` el foco vuelve a la fila que lo abrió. */
  protected cerrar(devolverFoco = true): void {
    const id = this.focoPrevio;
    this.seleccion.set(null);
    this.focoPrevio = null;
    if (!devolverFoco) return;
    setTimeout(() => {
      const fila = Array.from(
        this.anfitrion.nativeElement.querySelectorAll<HTMLElement>('[data-entrada]'),
      ).find((f) => f.dataset['id'] === id);
      (
        fila?.querySelector<HTMLElement>('[data-detalle]') ??
        this.anfitrion.nativeElement.querySelector<HTMLElement>('[data-consultar]')
      )?.focus();
    });
  }
}
