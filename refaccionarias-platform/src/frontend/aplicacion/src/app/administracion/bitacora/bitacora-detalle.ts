import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { formatearFechaHora } from '@nucleo';
import type { RegistroDeBitacora } from '@nucleo/control';
import { Boton, DATOS_SUPERPOSICION, RefSuperposicion } from '@ui';
import { calcularDiferencia } from './diferencia';

/**
 * Detalle de un registro de bitácora (IT-020, alcance 4): quién, cuándo y qué, con los valores
 * anteriores y nuevos como diferencia. Es solo lectura: no tiene ninguna acción de cambio.
 */
@Component({
  selector: 'app-bitacora-detalle',
  imports: [Boton],
  template: `
    <div class="formulario">
      <dl class="datos" data-datos>
        <div>
          <dt>Fecha</dt>
          <dd>{{ fecha() }}</dd>
        </div>
        <div>
          <dt>Usuario</dt>
          <dd>{{ r.usuario.nombre }}</dd>
        </div>
        <div>
          <dt>Acción</dt>
          <dd class="codigo">{{ r.accion }}</dd>
        </div>
        <div>
          <dt>Entidad</dt>
          <dd>
            {{ r.entidad }} <span class="codigo">{{ r.entidadId }}</span>
          </dd>
        </div>
        @if (r.dispositivoId) {
          <div>
            <dt>Terminal</dt>
            <dd class="codigo">{{ r.dispositivoId }}</dd>
          </div>
        }
        @if (r.autorizacionId) {
          <div>
            <dt>Autorización</dt>
            <dd class="codigo">{{ r.autorizacionId }}</dd>
          </div>
        }
        @if (r.correlacion) {
          <div>
            <dt>Correlación</dt>
            <dd class="codigo">{{ r.correlacion }}</dd>
          </div>
        }
      </dl>

      <section class="seccion" aria-labelledby="bitacora-diferencia">
        <h3 id="bitacora-diferencia">Qué cambió</h3>
        @if (filas().length === 0) {
          <p class="texto" data-sin-cambios>Este registro no guardó valores.</p>
        } @else {
          <table class="tabla-diferencia" data-diferencia>
            <caption class="solo-lectura">
              Valores anteriores y nuevos por campo
            </caption>
            <thead>
              <tr>
                <th scope="col">Campo</th>
                <th scope="col">Antes</th>
                <th scope="col">Después</th>
              </tr>
            </thead>
            <tbody>
              @for (f of filas(); track f.campo) {
                <tr [attr.data-cambio]="f.cambio">
                  <th scope="row" class="codigo">{{ f.campo }}</th>
                  <td class="codigo">{{ f.antes }}</td>
                  <td class="codigo">{{ f.despues }}</td>
                </tr>
              }
            </tbody>
          </table>
        }
      </section>

      <div class="acciones">
        <button uiBoton type="button" (click)="ref.cerrar()">Cerrar</button>
      </div>
    </div>
  `,
  styleUrls: ['../compartido/estilos.css', '../compartido/estilos-control.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class BitacoraDetalle {
  protected readonly ref = inject(RefSuperposicion);
  protected readonly r = inject(DATOS_SUPERPOSICION) as RegistroDeBitacora;
  protected readonly fecha = computed(() => formatearFechaHora(this.r.creadoEn));
  protected readonly filas = computed(() =>
    calcularDiferencia(this.r.valoresAnteriores, this.r.valoresNuevos),
  );
}
