import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { esMayor } from '@nucleo/comun/decimal';
import type { ErrorDeApi } from '@nucleo/comun/llamar-api';
import { FinanzasServicio } from '@nucleo/finanzas';
import type { AplicacionDeSaldoFavorProveedor, SaldoFavorProveedor } from '@nucleo/finanzas';
import {
  Aviso,
  Boton,
  DATOS_SUPERPOSICION,
  Insignia,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { mostrarFecha } from '../ter-cat/comun';
import { importeFin } from './comun-fin';
import { PERMISOS_FIN } from './permisos';
import { SaldoFavorProveedorAplicar } from './saldos-favor-proveedor-aplicar';
import { SaldoFavorProveedorReversa } from './saldos-favor-proveedor-reversa';

export interface DatosDelDetalleDeSaldoFavorProveedor {
  readonly id: string;
}

/** De dónde viene el saldo; un origen que no se conoce se muestra tal cual, sin inventarle nombre. */
const ORIGENES: Readonly<Record<string, string>> = {
  'com.documento_proveedor': 'Nota de crédito del proveedor',
};
export const origenDeSaldoProveedor = (s: Pick<SaldoFavorProveedor, 'origen'>): string =>
  ORIGENES[s.origen.tipo] ?? s.origen.tipo;

/** Solo una aplicación vigente se revierte: nunca una ya revertida ni la fila de una reversa. */
export const esReversible = (a: AplicacionDeSaldoFavorProveedor): boolean =>
  a.tipo === 'aplicacion' && a.estado === 'vigente' && !a.reversaId;

/**
 * Detalle de un saldo a favor de proveedor (IT-631; SPEC-FIN-002 §5.2): origen, importe, aplicado, saldo y sus aplicaciones,
 * vigentes o revertidas, con sus reversas. Con `fin.cxp.administrar` se aplica a un documento abierto del mismo proveedor y
 * se revierte una aplicación vigente. Al terminar cualquiera de las dos se vuelven a leer este saldo y la lista: los saldos
 * son del servidor.
 */
@Component({
  selector: 'app-saldo-favor-proveedor-detalle',
  imports: [Aviso, Boton, Insignia],
  template: `
    @if (errorLectura(); as e) {
      <ui-aviso tono="peligro" data-error-lectura>
        {{ e.mensaje }}
        <button uiBoton type="button" data-releer (click)="leer()">Reintentar</button>
      </ui-aviso>
    } @else if (saldo(); as s) {
      <dl class="datos" data-saldo-favor>
        <dt>Proveedor</dt>
        <dd>{{ s.proveedor.nombre }}</dd>
        <dt>Origen</dt>
        <dd>{{ origen(s) }}</dd>
        <dt>Desde</dt>
        <dd>{{ fecha(s.creadoEn) }}</dd>
        <dt>Importe</dt>
        <dd>{{ importe(s.importe) }}</dd>
        <dt>Aplicado</dt>
        <dd data-aplicado>{{ importe(s.aplicado) }}</dd>
        <dt>Saldo</dt>
        <dd data-saldo>{{ importe(s.saldo) }}</dd>
      </dl>

      <h3>Aplicaciones</h3>
      @if (s.aplicaciones?.length) {
        <table class="tabla-simple" aria-label="Aplicaciones del saldo a favor" data-aplicaciones>
          <thead>
            <tr>
              <th scope="col">Fecha</th>
              <th scope="col">Movimiento</th>
              <th scope="col">Documento</th>
              <th scope="col" class="cifra">Importe</th>
              <th scope="col" class="cifra">Saldo del documento</th>
              <th scope="col">Estado</th>
              @if (puedeAdministrar()) {
                <th scope="col">Acciones</th>
              }
            </tr>
          </thead>
          <tbody>
            @for (a of s.aplicaciones; track a.id) {
              <tr data-aplicacion>
                <td>{{ fecha(a.creadoEn) }}</td>
                <td>{{ a.tipo === 'reversa' ? 'Reversa' : 'Aplicación' }}</td>
                <td>{{ a.folioProveedor }}</td>
                <td class="cifra">{{ importe(a.importe) }}</td>
                <td class="cifra">{{ importe(a.saldoDocumento) }}</td>
                <td>
                  @if (a.tipo === 'aplicacion') {
                    <ui-insignia
                      [tono]="a.estado === 'vigente' ? 'correcto' : 'neutra'"
                      [texto]="a.estado === 'vigente' ? 'Vigente' : 'Revertida'"
                    />
                  }
                </td>
                @if (puedeAdministrar()) {
                  <td>
                    @if (reversible(a)) {
                      <button
                        uiBoton
                        type="button"
                        variante="fantasma"
                        data-revertir
                        (click)="revertir(a)"
                      >
                        Revertir
                      </button>
                    }
                  </td>
                }
              </tr>
            }
          </tbody>
        </table>
      } @else {
        <p class="texto" data-sin-aplicaciones>Este saldo a favor no se ha aplicado.</p>
      }
      <div class="acciones">
        <button
          uiBoton
          type="button"
          variante="fantasma"
          data-cerrar
          (click)="ref.intentarCerrar(false)"
        >
          Cerrar
        </button>
        @if (puedeAplicar()) {
          <button uiBoton type="button" variante="primario" data-aplicar (click)="aplicar()">
            Aplicar a un documento
          </button>
        }
      </div>
    } @else {
      <p class="texto" role="status">Cargando el saldo a favor…</p>
    }
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SaldoFavorProveedorDetalle {
  private readonly api = inject(FinanzasServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDelDetalleDeSaldoFavorProveedor;
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);

  protected readonly saldo = signal<SaldoFavorProveedor | null>(null);
  protected readonly errorLectura = signal<ErrorDeApi | null>(null);
  private lectura = 0;

  protected readonly puedeAdministrar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_FIN.cxpAdministrar),
  );
  protected readonly puedeAplicar = computed(() => {
    const s = this.saldo();
    return this.puedeAdministrar() && !!s && s.estado === 'vigente' && esMayor(s.saldo, 0);
  });

  protected readonly importe = (n: number) => importeFin(n);
  protected readonly fecha = (f: string) => mostrarFecha(f);
  protected readonly origen = origenDeSaldoProveedor;
  protected readonly reversible = esReversible;

  constructor() {
    void this.leer();
  }

  protected async leer(): Promise<void> {
    const mia = ++this.lectura;
    this.errorLectura.set(null);
    const r = await this.api.obtenerSaldoFavorProveedor(this.datos.id);
    if (mia !== this.lectura || this.ref.cerrada) return;
    if (r.ok) this.saldo.set(r.valor);
    else this.errorLectura.set(r.error);
  }

  /** Tras aplicar o revertir: este saldo y la lista de atrás, de nuevo del servidor. */
  private releer(): void {
    void this.leer();
    this.ref.releer();
  }

  protected aplicar(): void {
    const s = this.saldo();
    if (!s || !this.puedeAplicar()) return;
    this.superposicion.abrirDialogo<boolean, { saldo: SaldoFavorProveedor }>(
      SaldoFavorProveedorAplicar,
      {
        titulo: 'Aplicar el saldo a favor',
        datos: { saldo: s },
        ancho: 'amplio',
        releer: () => this.releer(),
      },
    );
  }

  protected revertir(a: AplicacionDeSaldoFavorProveedor): void {
    if (!this.puedeAdministrar() || !esReversible(a)) return;
    this.superposicion.abrirDialogo<boolean, { aplicacion: AplicacionDeSaldoFavorProveedor }>(
      SaldoFavorProveedorReversa,
      {
        titulo: `Revertir la aplicación a ${a.folioProveedor}`,
        datos: { aplicacion: a },
        releer: () => this.releer(),
      },
    );
  }
}
