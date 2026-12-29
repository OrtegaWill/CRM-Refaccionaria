import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { SesionServicio, tienePermiso } from '@nucleo';
import { FinanzasServicio } from '@nucleo/finanzas';
import { ETIQUETA_DESCUENTO_POR_LIQUIDACION } from '@nucleo/finanzas/finanzas.mensajes';
import type {
  ErrorDeApi,
  EstadoDeCuenta as DatosDeEstadoDeCuenta,
  MovimientoDeCuenta,
} from '@nucleo/finanzas';
import { Aviso, Boton, EstadoVacio } from '@ui';
import { SelectorTercero } from '../compras/selector-tercero';
import { esFecha } from '../inventarios/comun-inv';
import { mostrarFecha } from '../ter-cat/comun';
import { escaparHtml, ImpresionServicio } from '../ventas/impresion';
import {
  ETIQUETA_DE_MOVIMIENTO,
  MARCA_DE_SALDO_INICIAL,
  diasVencidos,
  importeFin,
  marcaDeSaldoInicial,
  MENSAJE_SIN_CREDITO,
} from './comun-fin';
import { PERMISOS_FIN } from './permisos';

/**
 * El `cargo` de un saldo inicial no es una venta a crédito: lleva su marca con la referencia anterior (§14.4). El
 * `descuento` es el descuento por liquidación (§15.6): va en la columna de abonos, pero no es dinero.
 */
export function etiquetaDeMovimiento(x: MovimientoDeCuenta): string {
  const base =
    x.tipo === 'descuento'
      ? ETIQUETA_DESCUENTO_POR_LIQUIDACION
      : (ETIQUETA_DE_MOVIMIENTO[x.tipo] ?? x.tipo);
  const marca = marcaDeSaldoInicial(x, x.documento.folio);
  if (!marca) return base;
  return x.tipo === 'cargo' ? marca : `${base} (${MARCA_DE_SALDO_INICIAL.toLowerCase()})`;
}

/** `fecha` de un movimiento es un instante en UTC: se dice el día del equipo. `vence` y `fechaDocumento` ya son solo fecha. */
const diaDelEquipo = (instante: string) => mostrarFecha(instante).slice(0, 10);

/**
 * El periodo como instantes. El servidor filtra `fecha >= desde` y `fecha < hasta` y lee una fecha sola como medianoche UTC:
 * «desde» es el inicio de ese día del equipo y «hasta» el inicio del día siguiente, para que el día «hasta» quede dentro.
 */
function periodoComoInstantes(desde: string, hasta: string) {
  const inicio = (texto: string, mas: number) => {
    const [a, m, d] = texto.split('-').map(Number);
    return new Date(a, m - 1, d + mas).toISOString();
  };
  return { desde: desde ? inicio(desde, 0) : null, hasta: hasta ? inicio(hasta, 1) : null };
}

/**
 * La página que se imprime: todo escapado y sin estilos externos. Los importes son los que dijo el servidor; el periodo, las
 * fechas que escribió la persona (no los instantes que devuelve el servidor).
 */
export function htmlDeEstadoDeCuenta(
  e: DatosDeEstadoDeCuenta,
  escrito: { desde: string; hasta: string } = { desde: '', hasta: '' },
): string {
  const m = (n: number) => escaparHtml(importeFin(n, e.moneda));
  const filas = e.movimientos
    .map(
      (x) =>
        `<tr><td>${escaparHtml(diaDelEquipo(x.fecha))}</td><td>${escaparHtml(etiquetaDeMovimiento(x))}</td><td>${escaparHtml(x.documento.folio)}</td><td class="c">${x.cargo ? m(x.cargo) : ''}</td><td class="c">${x.abono ? m(x.abono) : ''}</td><td class="c">${m(x.saldo)}</td></tr>`,
    )
    .join('');
  const abiertos = e.documentosAbiertos
    .map(
      (d) =>
        `<tr><td>${escaparHtml(d.folio)}</td><td>${escaparHtml(d.vence.slice(0, 10))}</td><td class="c">${m(d.saldo)}</td><td>${escaparHtml(diasVencidos(d.diasVencido))}</td></tr>`,
    )
    .join('');
  const periodo =
    escrito.desde || escrito.hasta
      ? ` · ${escaparHtml(escrito.desde || 'inicio')} a ${escaparHtml(escrito.hasta || 'hoy')}`
      : '';
  return `<!doctype html><html lang="es-MX"><head><meta charset="utf-8"><title>Estado de cuenta</title><style>body{font:12px/1.4 sans-serif;margin:16px}table{width:100%;border-collapse:collapse;margin-bottom:12px}th,td{border-bottom:1px solid #999;padding:3px 6px;text-align:left}.c{text-align:right}</style></head><body><h1>Estado de cuenta</h1><p><strong>${escaparHtml(e.tercero.nombre)}</strong>${periodo}</p><p>Saldo inicial: ${m(e.saldoInicial)}</p><table aria-label="Movimientos"><thead><tr><th scope="col">Fecha</th><th scope="col">Movimiento</th><th scope="col">Documento</th><th scope="col" class="c">Cargo</th><th scope="col" class="c">Abono</th><th scope="col" class="c">Saldo</th></tr></thead><tbody>${filas}</tbody></table><p>Saldo final: <strong>${m(e.saldoFinal)}</strong> · Saldo a favor: ${m(e.saldoFavor.saldo)} · Disponible: ${m(e.disponible)}</p><h2>Documentos abiertos</h2><table aria-label="Documentos abiertos"><thead><tr><th scope="col">Folio</th><th scope="col">Vence</th><th scope="col" class="c">Saldo</th><th scope="col">Vencido</th></tr></thead><tbody>${abiertos}</tbody></table></body></html>`;
}

/**
 * Estado de cuenta de un cliente (IT-038; SPEC-FIN-001 §5.1, FR-FIN-005). Movimientos en orden de fecha con el saldo corrido que
 * dijo el servidor, documentos abiertos, saldo a favor y crédito disponible. **La pantalla no suma ni resta nada**: todo lo
 * trae derivado el servidor. Es imprimible. Sin antigüedad de saldos en E1.
 */
import { CampoFecha, validarPeriodo } from '../administracion/compartido/campo-fecha';

@Component({
  selector: 'app-estado-cuenta',
  imports: [CampoFecha, Aviso, Boton, EstadoVacio, SelectorTercero],
  template: `
    <section class="pagina" aria-labelledby="titulo-estado-cuenta">
      <header class="encabezado">
        <h2 id="titulo-estado-cuenta">Estado de cuenta</h2>
        @if (estado()) {
          <button uiBoton type="button" data-imprimir (click)="imprimir()">Imprimir</button>
        }
      </header>
      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para ver estados de cuenta">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        <div class="herramientas">
          <app-selector-tercero
            combo
            etiqueta="Cliente"
            rol="cliente"
            [valor]="clienteId()"
            (valorChange)="cambiarCliente($event)"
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
            [disabled]="!clienteId()"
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
        } @else if (estado(); as e) {
          <dl class="datos" data-resumen>
            <dt>Cliente</dt>
            <dd>{{ e.tercero.nombre }}</dd>
            @if (e.linea) {
              <dt>Crédito</dt>
              <dd data-linea>
                Límite {{ importe(e.linea.limite, e.moneda) }}, plazo {{ e.linea.diasPlazo }} días
                @if (e.linea.estado === 'cancelada') {
                  (cancelado)
                }
              </dd>
            } @else {
              <dt>Crédito</dt>
              <dd data-sin-credito>{{ sinCredito }}</dd>
            }
            <dt>Saldo inicial</dt>
            <dd data-saldo-inicial>{{ importe(e.saldoInicial, e.moneda) }}</dd>
            <dt>Saldo final</dt>
            <dd data-saldo-final>{{ importe(e.saldoFinal, e.moneda) }}</dd>
            <dt>Saldo a favor</dt>
            <dd data-saldo-favor>{{ importe(e.saldoFavor.saldo, e.moneda) }}</dd>
            <dt>Crédito disponible</dt>
            <dd data-disponible>{{ importe(e.disponible, e.moneda) }}</dd>
            @if (e.vencido.bloqueado) {
              <dt>Vencido</dt>
              <dd data-vencido>{{ importe(e.vencido.importe, e.moneda) }}</dd>
            }
          </dl>
          <div class="marco-tabla">
            <table class="tabla-simple" aria-label="Movimientos" data-movimientos>
              <thead>
                <tr>
                  <th scope="col">Fecha</th>
                  <th scope="col">Movimiento</th>
                  <th scope="col">Documento</th>
                  <th scope="col">Referencia</th>
                  <th scope="col" class="cifra">Cargo</th>
                  <th scope="col" class="cifra">Abono</th>
                  <th scope="col" class="cifra">Saldo</th>
                </tr>
              </thead>
              <tbody>
                @for (x of e.movimientos; track $index) {
                  <tr data-movimiento>
                    <td>{{ dia(x.fecha) }}</td>
                    <td>{{ tipo(x) }}</td>
                    <td>{{ x.documento.folio }}</td>
                    <td>{{ x.referencia ?? '' }}</td>
                    <td class="cifra">{{ x.cargo ? importe(x.cargo, e.moneda) : '' }}</td>
                    <td class="cifra">{{ x.abono ? importe(x.abono, e.moneda) : '' }}</td>
                    <td class="cifra">{{ importe(x.saldo, e.moneda) }}</td>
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
                  <th scope="col">Folio</th>
                  <th scope="col">Fecha</th>
                  <th scope="col">Vence</th>
                  <th scope="col" class="cifra">Importe</th>
                  <th scope="col" class="cifra">Saldo</th>
                  <th scope="col" class="cifra">Vencido hace</th>
                </tr>
              </thead>
              <tbody>
                @for (d of e.documentosAbiertos; track d.id) {
                  <tr data-abierto>
                    <td>{{ d.folio }}</td>
                    <td>{{ d.fechaDocumento.slice(0, 10) }}</td>
                    <td>{{ d.vence.slice(0, 10) }}</td>
                    <td class="cifra">{{ importe(d.importe, e.moneda) }}</td>
                    <td class="cifra">{{ importe(d.saldo, e.moneda) }}</td>
                    <td class="cifra">{{ dias(d.diasVencido) }}</td>
                  </tr>
                } @empty {
                  <tr>
                    <td colspan="6" data-sin-abiertos>No debe nada.</td>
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
export class EstadoDeCuenta {
  private readonly api = inject(FinanzasServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly router = inject(Router);
  private readonly impresion = inject(ImpresionServicio);

  protected readonly sinPermiso = computed(
    () =>
      this.sesion.permisosListos() &&
      !tienePermiso(this.sesion.permisos(), PERMISOS_FIN.credito) &&
      !tienePermiso(this.sesion.permisos(), PERMISOS_FIN.abono),
  );
  protected readonly clienteId = signal<string | null>(null);
  protected readonly desde = signal('');
  protected readonly hasta = signal('');
  protected readonly estado = signal<DatosDeEstadoDeCuenta | null>(null);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly errorFechas = signal<string | null>(null);
  /** Diseño 2026-12: cada fecha dice junto a ella si está mal escrita o fuera de orden, mientras se escribe. */
  protected readonly periodo = computed(() => validarPeriodo(this.desde(), this.hasta()));
  protected readonly falloImpresion = signal(false);
  protected readonly sinCredito = MENSAJE_SIN_CREDITO;
  protected importe = importeFin;
  protected dias = diasVencidos;
  protected dia = diaDelEquipo;
  protected tipo = etiquetaDeMovimiento;
  private numero = 0;
  /** Las fechas escritas de la consulta pintada. */
  private escrito = { desde: '', hasta: '' };

  protected cambiarCliente(id: string | null): void {
    this.clienteId.set(id);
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
    this.estado.set(null);
    this.error.set(null);
    this.cargando.set(false);
    this.falloImpresion.set(false);
  }

  protected async consultar(): Promise<void> {
    const id = this.clienteId();
    if (!id) return;
    const d = this.desde().trim();
    const h = this.hasta().trim();
    this.errorFechas.set(
      (d && !esFecha(d)) || (h && !esFecha(h)) ? 'Escribe las fechas como AAAA-MM-DD.' : null,
    );
    if (!this.errorFechas() && d && h && d > h) {
      this.errorFechas.set('«Desde» no puede ser posterior a «Hasta».');
    }
    if (this.errorFechas()) return;
    const mia = ++this.numero;
    this.cargando.set(true);
    this.error.set(null);
    this.estado.set(null);
    const r = await this.api.estadoDeCuenta(id, periodoComoInstantes(d, h));
    if (mia !== this.numero) return;
    this.cargando.set(false);
    this.escrito = { desde: d, hasta: h };
    if (r.ok) this.estado.set(r.valor);
    else this.error.set(r.error);
  }

  protected imprimir(): void {
    const e = this.estado();
    if (!e) return;
    this.falloImpresion.set(!this.impresion.imprimir(htmlDeEstadoDeCuenta(e, this.escrito)));
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
