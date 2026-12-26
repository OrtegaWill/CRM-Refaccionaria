import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { SesionServicio, tienePermiso } from '@nucleo';
import { FinanzasServicio } from '@nucleo/finanzas';
import type {
  ErrorDeApi,
  EstadoDeCuentaProveedor as DatosDeEstadoDeCuentaProveedor,
  MovimientoDeCuentaProveedor,
  PeriodoDeEstadoDeCuentaProveedor,
} from '@nucleo/finanzas';
import { Aviso, Boton, EstadoVacio } from '@ui';
import { SelectorTercero } from '../compras/selector-tercero';
import { esFecha } from '../inventarios/comun-inv';
import { mostrarFecha } from '../ter-cat/comun';
import { escaparHtml, ImpresionServicio } from '../ventas/impresion';
import { diasVencidos, importeFin } from './comun-fin';
import { PERMISOS_FIN } from './permisos';

/** Los tipos de SPEC-FIN-002 §5.2. Uno que no esté aquí se enseña tal cual. */
export const ETIQUETA_DE_MOVIMIENTO_PROVEEDOR: Readonly<Record<string, string>> = {
  cargo: 'Documento por pagar',
  pago: 'Pago',
  saldoFavor: 'Saldo a favor aplicado',
  cancelacion: 'Cancelación',
  reversa: 'Reversa',
};

/** La referencia que no es folio de pago llega como tipo de origen (D3): la conocida se dice legible; otra, tal cual. */
export const REFERENCIA_LEGIBLE: Readonly<Record<string, string>> = {
  'com.documento_proveedor': 'Documento del proveedor',
};

export const etiquetaDeMovimientoProveedor = (x: MovimientoDeCuentaProveedor): string =>
  ETIQUETA_DE_MOVIMIENTO_PROVEEDOR[x.tipo] ?? x.tipo;

export const referenciaLegible = (r: string | null | undefined): string =>
  r ? (REFERENCIA_LEGIBLE[r] ?? r) : '';

/** `fecha` de un movimiento es un instante en UTC: se dice el día del equipo. Las de los documentos ya son solo fecha. */
const diaDelEquipo = (instante: string) => mostrarFecha(instante).slice(0, 10);

const medianoche = (dia: string, mas = 0): Date => {
  const [a, m, d] = dia.split('-').map(Number);
  return new Date(a, m - 1, d + mas);
};

/**
 * El periodo como instantes (D1 de IT-636). El servidor filtra `fecha >= desde` y `fecha < hasta`: «desde» es el inicio de ese
 * día del equipo y «hasta» el inicio del día siguiente, para que el día «hasta» quede dentro. Van en UTC (`toISOString`).
 */
export function periodoComoInstantes(
  desde: string,
  hasta: string,
): PeriodoDeEstadoDeCuentaProveedor {
  return {
    desde: desde ? medianoche(desde).toISOString() : null,
    hasta: hasta ? medianoche(hasta, 1).toISOString() : null,
  };
}

/** Lo consultado: la respuesta junto con el periodo que se pidió, para que lo impreso diga lo mismo. */
export interface ConsultaDeEstadoProveedor {
  readonly datos: DatosDeEstadoDeCuentaProveedor;
  readonly desde: string;
  readonly hasta: string;
}

/** La página que se imprime: todo escapado, sin estilos externos y con los importes del servidor. */
export function htmlDeEstadoDeCuentaProveedor(c: ConsultaDeEstadoProveedor): string {
  const e = c.datos;
  const m = (n: number) => escaparHtml(importeFin(n, e.moneda));
  const filas = e.movimientos
    .map(
      (x) =>
        `<tr><td>${escaparHtml(diaDelEquipo(x.fecha))}</td><td>${escaparHtml(etiquetaDeMovimientoProveedor(x))}</td><td>${escaparHtml(x.documento.folio)}</td><td>${escaparHtml(referenciaLegible(x.referencia))}</td><td class="c">${x.cargo ? m(x.cargo) : ''}</td><td class="c">${x.abono ? m(x.abono) : ''}</td><td class="c">${m(x.saldo)}</td></tr>`,
    )
    .join('');
  const abiertos = e.documentosAbiertos
    .map(
      (d) =>
        `<tr><td>${escaparHtml(d.folioProveedor)}</td><td>${escaparHtml(d.fechaDocumento.slice(0, 10))}</td><td>${escaparHtml(d.vence.slice(0, 10))}</td><td class="c">${m(d.importe)}</td><td class="c">${m(d.saldo)}</td><td>${escaparHtml(diasVencidos(d.diasVencido))}</td><td>${escaparHtml(d.fechaProgramada?.slice(0, 10) ?? '')}</td></tr>`,
    )
    .join('');
  const periodo =
    c.desde || c.hasta
      ? ` · ${escaparHtml(c.desde || 'inicio')} a ${escaparHtml(c.hasta || 'hoy')}`
      : '';
  return `<!doctype html><html lang="es-MX"><head><meta charset="utf-8"><title>Estado de cuenta del proveedor</title><style>body{font:12px/1.4 sans-serif;margin:16px}table{width:100%;border-collapse:collapse;margin-bottom:12px}th,td{border-bottom:1px solid #999;padding:3px 6px;text-align:left}.c{text-align:right}</style></head><body><h1>Estado de cuenta del proveedor</h1><p><strong>${escaparHtml(e.proveedor.nombre)}</strong>${periodo}</p><p>Saldo inicial: ${m(e.saldoInicial)}</p><table aria-label="Movimientos"><thead><tr><th scope="col">Fecha</th><th scope="col">Movimiento</th><th scope="col">Folio</th><th scope="col">Referencia</th><th scope="col" class="c">Cargo</th><th scope="col" class="c">Abono</th><th scope="col" class="c">Saldo</th></tr></thead><tbody>${filas}</tbody></table><p>Saldo final: <strong>${m(e.saldoFinal)}</strong> · Saldo a favor: ${m(e.saldosFavor.saldo)}</p><h2>Documentos abiertos</h2><table aria-label="Documentos abiertos"><thead><tr><th scope="col">Folio del proveedor</th><th scope="col">Fecha</th><th scope="col">Vence</th><th scope="col" class="c">Importe</th><th scope="col" class="c">Saldo</th><th scope="col">Vencido</th><th scope="col">Programado</th></tr></thead><tbody>${abiertos}</tbody></table></body></html>`;
}

/**
 * Estado de cuenta de un proveedor (IT-636; SPEC-FIN-002 §5.2, AC-V1B-17). Saldo inicial, movimientos con el saldo corrido del
 * servidor, saldo final, saldo a favor y documentos abiertos. **La pantalla no suma ni resta nada.** Es imprimible. Sin
 * antigüedad por rangos ni exportación. Con `fin.cxp.administrar` o `fin.cxp.consultar`.
 */
import { CampoFecha, validarPeriodo } from '../administracion/compartido/campo-fecha';

@Component({
  selector: 'app-estado-cuenta-proveedor',
  imports: [CampoFecha, Aviso, Boton, EstadoVacio, SelectorTercero],
  template: `
    <section class="pagina" aria-labelledby="titulo-estado-cuenta-proveedor">
      <header class="encabezado">
        <h2 id="titulo-estado-cuenta-proveedor">Estado de cuenta de proveedores</h2>
        @if (consulta()) {
          <button uiBoton type="button" data-imprimir (click)="imprimir()">Imprimir</button>
        }
      </header>
      @if (sinPermiso()) {
        <ui-estado-vacio
          variante="error"
          titulo="No tienes permiso para ver estados de cuenta de proveedores"
        >
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        <div class="herramientas">
          <app-selector-tercero
            combo
            etiqueta="Proveedor"
            rol="proveedor"
            [valor]="proveedorId()"
            (valorChange)="cambiarProveedor($event)"
          />
          <app-campo-fecha
            etiqueta="Desde (AAAA-MM-DD, opcional)"
            [valor]="desde()"
            [error]="periodo().desde"
            (valorChange)="cambiarDesde($event)"
          />
          <app-campo-fecha
            etiqueta="Hasta (AAAA-MM-DD, opcional)"
            [valor]="hasta()"
            [error]="periodo().hasta"
            (valorChange)="cambiarHasta($event)"
          />
          <button
            uiBoton
            type="button"
            variante="primario"
            data-consultar
            [disabled]="!proveedorId()"
            (click)="consultar()"
          >
            Consultar
          </button>
        </div>
        @if (errorFechas()) {
          <p class="ayuda" role="alert" data-error-fechas>{{ errorFechas() }}</p>
        }
        @if (falloImpresion()) {
          <ui-aviso tono="advertencia" data-error-impresion>
            No se pudo imprimir. El estado de cuenta sigue aquí: vuelve a intentarlo.
          </ui-aviso>
        }
        @if (cargando()) {
          <p class="texto" role="status">Cargando estado de cuenta…</p>
        } @else if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            <button uiBoton type="button" (click)="consultar()">Reintentar</button>
          </ui-aviso>
        } @else if (consulta(); as c) {
          <dl class="datos" data-resumen>
            <dt>Proveedor</dt>
            <dd>{{ c.datos.proveedor.nombre }}</dd>
            <dt>Saldo inicial</dt>
            <dd data-saldo-inicial>{{ importe(c.datos.saldoInicial, c.datos.moneda) }}</dd>
            <dt>Saldo final</dt>
            <dd data-saldo-final>{{ importe(c.datos.saldoFinal, c.datos.moneda) }}</dd>
            <dt>Saldo a favor</dt>
            <dd data-saldo-favor>{{ importe(c.datos.saldosFavor.saldo, c.datos.moneda) }}</dd>
          </dl>
          <div class="marco-tabla">
            <table class="tabla-simple" aria-label="Movimientos" data-movimientos>
              <thead>
                <tr>
                  <th scope="col">Fecha</th>
                  <th scope="col">Movimiento</th>
                  <th scope="col">Folio</th>
                  <th scope="col">Referencia</th>
                  <th scope="col" class="cifra">Cargo</th>
                  <th scope="col" class="cifra">Abono</th>
                  <th scope="col" class="cifra">Saldo</th>
                </tr>
              </thead>
              <tbody>
                @for (x of c.datos.movimientos; track $index) {
                  <tr data-movimiento>
                    <td>{{ dia(x.fecha) }}</td>
                    <td>{{ tipo(x) }}</td>
                    <td>{{ x.documento.folio }}</td>
                    <td>{{ referencia(x.referencia) }}</td>
                    <td class="cifra">{{ x.cargo ? importe(x.cargo, c.datos.moneda) : '' }}</td>
                    <td class="cifra">{{ x.abono ? importe(x.abono, c.datos.moneda) : '' }}</td>
                    <td class="cifra">{{ importe(x.saldo, c.datos.moneda) }}</td>
                  </tr>
                } @empty {
                  <tr>
                    <td colspan="7" data-sin-movimientos>No hay movimientos en ese periodo.</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          <h3>Documentos abiertos</h3>
          <div class="marco-tabla">
            <table class="tabla-simple" aria-label="Documentos abiertos" data-abiertos>
              <thead>
                <tr>
                  <th scope="col">Folio del proveedor</th>
                  <th scope="col">Fecha</th>
                  <th scope="col">Vence</th>
                  <th scope="col" class="cifra">Importe</th>
                  <th scope="col" class="cifra">Saldo</th>
                  <th scope="col" class="cifra">Vencido hace</th>
                  <th scope="col">Programado</th>
                </tr>
              </thead>
              <tbody>
                @for (d of c.datos.documentosAbiertos; track d.id) {
                  <tr data-abierto>
                    <td>{{ d.folioProveedor }}</td>
                    <td>{{ d.fechaDocumento.slice(0, 10) }}</td>
                    <td>{{ d.vence.slice(0, 10) }}</td>
                    <td class="cifra">{{ importe(d.importe, c.datos.moneda) }}</td>
                    <td class="cifra">{{ importe(d.saldo, c.datos.moneda) }}</td>
                    <td class="cifra">{{ dias(d.diasVencido) }}</td>
                    <td>
                      {{ d.fechaProgramada ? d.fechaProgramada.slice(0, 10) : 'Sin programar' }}
                    </td>
                  </tr>
                } @empty {
                  <tr>
                    <td colspan="7" data-sin-abiertos>No hay documentos abiertos.</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      }
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class EstadoDeCuentaProveedor {
  private readonly api = inject(FinanzasServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly router = inject(Router);
  private readonly impresion = inject(ImpresionServicio);

  protected readonly sinPermiso = computed(
    () =>
      this.sesion.permisosListos() &&
      !tienePermiso(this.sesion.permisos(), PERMISOS_FIN.cxpAdministrar) &&
      !tienePermiso(this.sesion.permisos(), PERMISOS_FIN.cxpConsultar),
  );
  protected readonly proveedorId = signal<string | null>(null);
  protected readonly desde = signal('');
  protected readonly hasta = signal('');
  protected readonly consulta = signal<ConsultaDeEstadoProveedor | null>(null);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly errorFechas = signal<string | null>(null);
  /** Diseño 2026-12: cada fecha dice junto a ella si está mal escrita o fuera de orden, mientras se escribe. */
  protected readonly periodo = computed(() => validarPeriodo(this.desde(), this.hasta()));
  protected readonly falloImpresion = signal(false);
  protected importe = importeFin;
  protected dias = diasVencidos;
  protected dia = diaDelEquipo;
  protected tipo = etiquetaDeMovimientoProveedor;
  protected referencia = referenciaLegible;
  private numero = 0;

  protected cambiarProveedor(id: string | null): void {
    this.proveedorId.set(id);
    this.descartarConsulta();
  }

  protected cambiarDesde(texto: string): void {
    this.desde.set(texto);
    this.descartarConsulta();
  }

  protected cambiarHasta(texto: string): void {
    this.hasta.set(texto);
    this.descartarConsulta();
  }

  /** Con otro filtro, lo pintado y lo que venga en camino son de otra consulta: no se enseñan ni se imprimen. */
  private descartarConsulta(): void {
    this.numero++;
    this.consulta.set(null);
    this.error.set(null);
    this.cargando.set(false);
    this.falloImpresion.set(false);
  }

  protected async consultar(): Promise<void> {
    const id = this.proveedorId();
    if (!id) return;
    const d = this.desde().trim();
    const h = this.hasta().trim();
    this.errorFechas.set(
      (d && !esFecha(d)) || (h && !esFecha(h)) ? 'Escribe las fechas como AAAA-MM-DD.' : null,
    );
    if (this.errorFechas()) return;
    const mia = ++this.numero;
    this.cargando.set(true);
    this.error.set(null);
    this.consulta.set(null);
    this.falloImpresion.set(false);
    const r = await this.api.estadoDeCuentaProveedor(id, periodoComoInstantes(d, h));
    if (mia !== this.numero) return;
    this.cargando.set(false);
    if (r.ok) this.consulta.set({ datos: r.valor, desde: d, hasta: h });
    else this.error.set(r.error);
  }

  protected imprimir(): void {
    const c = this.consulta();
    if (!c) return;
    this.falloImpresion.set(!this.impresion.imprimir(htmlDeEstadoDeCuentaProveedor(c)));
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
