import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { esMayor } from '@nucleo/comun/decimal';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import { uuidV7 } from '@nucleo/comun/identificadores';
import type { ResultadoApi } from '@nucleo/comun/llamar-api';
import {
  Aviso,
  Boton,
  Campo,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { operacionEnDialogo } from '@ui/superposicion/operacion-en-dialogo';
import { confirmar } from '../administracion/compartido/confirmacion';
import { SelectorConcepto } from '../catalogo/selector-concepto';
import { PREGUNTA_DE_DESCARTE, capturaDeLaSesion } from '../inventarios/captura-sesion';
import { aCantidad, cantidad, errorDeCantidad, esFecha } from '../inventarios/comun-inv';
import { ConceptosDeInv } from '../inventarios/conceptos.servicio';
import { PERMISOS_COM } from './permisos';
import { RequisicionesServicio } from './requisicion.servicio';
import type { LineaDeRequisicionNueva, Requisicion } from './requisicion.servicio';
import { esYaRegistrada } from './operacion';

interface LineaEnCaptura {
  readonly lineaId: string;
  readonly conceptoId: string;
  readonly cantidad: number;
  readonly fechaRequerida: string;
  readonly nota: string;
  readonly texto: string;
}

type Respuesta = ResultadoApi<Requisicion>;

/**
 * Alta de una requisición (IT-402; SPEC-COM-002 §5.1, FR-COM-006, US-COM-010). Área, observaciones y líneas de producto con
 * cantidad, fecha requerida y nota. **No pide ni muestra costos**: quien pide mercancía no cotiza. Con la respuesta perdida
 * el envío queda congelado y solo se repite igual, con la misma clave (L27); un 409 «ya registrada» es un éxito y se lee por
 * su `requisicionId`.
 */
@Component({
  selector: 'app-requisicion-formulario',
  imports: [Aviso, Boton, Campo, SelectorConcepto],
  template: `
    <form
      class="formulario"
      novalidate
      (submit)="registrar($event)"
      (keydown.enter)="sinEnvioImplicito($event)"
    >
      @if (!puedeCapturar()) {
        <ui-aviso tono="advertencia" data-sin-permiso>
          No tiene permiso para registrar requisiciones.
        </ui-aviso>
      } @else {
        @if (!puedeBuscarConceptos()) {
          <ui-aviso tono="advertencia" data-sin-catalogo>
            Para elegir productos necesita el permiso de consultar el catálogo.
          </ui-aviso>
        }
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
        }
        @if (envio.porConfirmar()) {
          <ui-aviso
            tono="advertencia"
            titulo="No sabemos si la requisición quedó registrada"
            data-por-confirmar
          >
            No se recibió respuesta. No la capture de nuevo: reintente con los mismos datos.
            <button
              uiBoton
              type="button"
              variante="primario"
              data-reintentar
              (click)="reintentar()"
            >
              Reintentar con los mismos datos
            </button>
          </ui-aviso>
        }
        <ui-campo etiqueta="Área (opcional)" [(valor)]="area" [deshabilitado]="bloqueado()" />
        <ui-campo
          etiqueta="Observaciones (opcional)"
          [(valor)]="observaciones"
          [deshabilitado]="bloqueado()"
        />
        <section class="seccion" aria-labelledby="titulo-lineas-requisicion">
          <h3 id="titulo-lineas-requisicion">Productos</h3>
          @if (puedeBuscarConceptos()) {
            <app-selector-concepto etiqueta="Producto" [(valor)]="concepto" />
          }
          <ui-campo
            etiqueta="Cantidad"
            (keydown.enter)="enterEnLinea($event)"
            [(valor)]="cantidadTexto"
            [error]="errorCantidad()"
            [deshabilitado]="bloqueado()"
          />
          <ui-campo
            etiqueta="Fecha requerida (AAAA-MM-DD, opcional)"
            (keydown.enter)="enterEnLinea($event)"
            [(valor)]="fechaTexto"
            [error]="errorFecha()"
            [deshabilitado]="bloqueado()"
          />
          <ui-campo
            etiqueta="Nota de la línea (opcional)"
            (keydown.enter)="enterEnLinea($event)"
            [(valor)]="notaTexto"
            [deshabilitado]="bloqueado()"
          />
          <button
            uiBoton
            type="button"
            data-agregar-linea
            [disabled]="bloqueado() || agregando()"
            (click)="agregarLinea()"
          >
            Agregar producto
          </button>
          @if (concepto() !== null) {
            <button
              uiBoton
              type="button"
              variante="fantasma"
              data-descartar-producto
              [disabled]="bloqueado() || agregando()"
              (click)="descartarProducto()"
            >
              Quitar el producto elegido
            </button>
          }
          @if (lineas().length) {
            <table class="tabla-simple" aria-label="Productos de la requisición" data-lineas>
              <thead>
                <tr>
                  <th scope="col">Producto</th>
                  <th scope="col" class="cifra">Cantidad</th>
                  <th scope="col">Fecha requerida</th>
                  <th scope="col">Nota</th>
                  <th scope="col">Acciones</th>
                </tr>
              </thead>
              <tbody>
                @for (l of lineas(); track l.lineaId) {
                  <tr data-linea>
                    <td>{{ l.texto }}</td>
                    <td class="cifra">{{ cant(l.cantidad) }}</td>
                    <td>{{ l.fechaRequerida }}</td>
                    <td>{{ l.nota }}</td>
                    <td>
                      <button
                        uiBoton
                        type="button"
                        variante="fantasma"
                        [attr.aria-label]="'Quitar ' + l.texto"
                        [disabled]="bloqueado()"
                        (click)="quitar(l.lineaId)"
                      >
                        Quitar
                      </button>
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          }
          @if (errorLineas()) {
            <p class="ayuda" role="alert" data-error-lineas>{{ errorLineas() }}</p>
          }
        </section>
      }
      <div class="acciones">
        <button
          uiBoton
          type="button"
          variante="fantasma"
          data-cancelar
          (click)="ref.intentarCerrar(false)"
        >
          Cancelar
        </button>
        @if (puedeCapturar()) {
          <button
            uiBoton
            type="submit"
            variante="primario"
            data-registrar
            [disabled]="bloqueado() || agregando() || operacion.enVuelo()"
          >
            Registrar requisición
          </button>
        }
      </div>
    </form>
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RequisicionFormulario {
  private readonly api = inject(RequisicionesServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly conceptos = inject(ConceptosDeInv);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  protected readonly ref = inject<RefSuperposicion<Requisicion | false>>(RefSuperposicion);

  /** Un identificador por captura: la base impide repetirlo aunque cambie la clave de idempotencia. */
  private readonly requisicionId = uuidV7();
  protected readonly envio = new EnvioCongelado<null, Respuesta>();
  protected readonly operacion = operacionEnDialogo(this.ref, {
    confirmarCierre: () =>
      confirmar(this.superposicion, {
        titulo: 'Requisición sin confirmar',
        mensaje:
          'La requisición pudo quedar registrada. Si cierra, revise la lista antes de capturarla otra vez.',
        textoConfirmar: 'Cerrar sin confirmar',
      }),
    sinRespuesta: () => this.envio.porConfirmar(),
    alDescartar: () =>
      this.hayCaptura() ? confirmar(this.superposicion, PREGUNTA_DE_DESCARTE) : true,
  });

  protected readonly puedeCapturar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_COM.requisicion),
  );
  protected readonly puedeBuscarConceptos = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_COM.consultarConceptos),
  );
  protected readonly area = signal('');
  protected readonly observaciones = signal('');
  protected readonly concepto = signal<string | null>(null);
  protected readonly cantidadTexto = signal('');
  protected readonly fechaTexto = signal('');
  protected readonly notaTexto = signal('');
  protected readonly lineas = signal<readonly LineaEnCaptura[]>([]);
  protected readonly errorCantidad = signal<string | null>(null);
  protected readonly errorFecha = signal<string | null>(null);
  protected readonly errorLineas = signal<string | null>(null);
  protected readonly error = signal<{ mensaje: string } | null>(null);
  protected readonly agregando = signal(false);
  /** Con un envío sin confirmar no se edita nada: se repite ese mismo envío. */
  protected readonly bloqueado = computed(
    () => this.envio.porConfirmar() || this.operacion.enVuelo(),
  );
  protected cant = cantidad;

  private readonly hayCaptura = () =>
    this.envio.porConfirmar() ||
    this.lineas().length > 0 ||
    this.area().trim() !== '' ||
    this.observaciones().trim() !== '';

  constructor() {
    capturaDeLaSesion(this.hayCaptura, () => {
      this.lineas.set([]);
      this.area.set('');
      this.observaciones.set('');
      this.envio.descartar();
    });
  }

  protected async agregarLinea(): Promise<void> {
    if (this.agregando()) return;
    this.errorCantidad.set(null);
    this.errorFecha.set(null);
    this.errorLineas.set(null);
    const id = this.concepto();
    const n = aCantidad(this.cantidadTexto());
    const fecha = this.fechaTexto().trim();
    if (!id) this.errorLineas.set('Elija el producto.');
    if (n === null || !esMayor(n, 0)) {
      this.errorCantidad.set(
        errorDeCantidad(this.cantidadTexto(), 'La cantidad debe ser mayor que cero.'),
      );
    }
    if (fecha && !esFecha(fecha)) this.errorFecha.set('Escriba la fecha como AAAA-MM-DD.');
    if (!id || n === null || !esMayor(n, 0) || (fecha && !esFecha(fecha))) return;
    if (this.lineas().some((l) => l.conceptoId === id)) {
      this.errorLineas.set('Un producto aparece dos veces en la requisición.');
      return;
    }
    this.agregando.set(true);
    const texto = await this.conceptos.etiqueta(id);
    this.agregando.set(false);
    this.lineas.update((l) => [
      ...l,
      {
        lineaId: uuidV7(),
        conceptoId: id,
        cantidad: n,
        fechaRequerida: fecha,
        nota: this.notaTexto().trim(),
        texto,
      },
    ]);
    this.descartarProducto();
  }

  /** Enter en un campo nunca envía el formulario: registrar es solo por su botón. */
  protected sinEnvioImplicito(evento: Event): void {
    if (evento.target instanceof HTMLInputElement) evento.preventDefault();
  }

  /** Enter en un campo de la línea en captura la agrega: es lo que se está escribiendo. */
  protected enterEnLinea(evento: Event): void {
    evento.preventDefault();
    if (!this.bloqueado()) void this.agregarLinea();
  }

  protected descartarProducto(): void {
    this.concepto.set(null);
    this.cantidadTexto.set('');
    this.fechaTexto.set('');
    this.notaTexto.set('');
    this.errorLineas.set(null);
    this.errorCantidad.set(null);
    this.errorFecha.set(null);
  }

  protected quitar(lineaId: string): void {
    this.lineas.update((l) => l.filter((x) => x.lineaId !== lineaId));
  }

  protected async registrar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.bloqueado() || this.agregando() || !this.puedeCapturar()) return;
    this.error.set(null);
    if (this.concepto() !== null) {
      this.errorLineas.set(
        'Hay un producto elegido sin agregar: agréguelo o quítelo antes de registrar.',
      );
      return;
    }
    if (this.lineas().length === 0) {
      this.errorLineas.set('Agregue al menos un producto.');
      return;
    }
    this.errorLineas.set(null);
    const area = this.area().trim();
    const observaciones = this.observaciones().trim();
    const cuerpo = {
      requisicionId: this.requisicionId,
      ...(area ? { area } : {}),
      ...(observaciones ? { observaciones } : {}),
      lineas: this.lineas().map<LineaDeRequisicionNueva>((l) => ({
        lineaId: l.lineaId,
        conceptoId: l.conceptoId,
        cantidad: l.cantidad,
        ...(l.fechaRequerida ? { fechaRequerida: l.fechaRequerida } : {}),
        ...(l.nota ? { nota: l.nota } : {}),
      })),
    };
    await this.enviar(() => this.envio.enviar(null, (k) => this.api.registrar(cuerpo, k)));
  }

  protected async reintentar(): Promise<void> {
    await this.enviar(() => this.envio.reintentar());
  }

  private async enviar(
    hacer: () => ReturnType<EnvioCongelado<null, Respuesta>['enviar']>,
  ): Promise<void> {
    const e = await this.operacion.enviar(hacer);
    if (!e) return;
    // Cerrado en vuelo: la lista ya se releyó; aquí no se toca nada ni se avisa sobre otra sesión.
    if (this.operacion.soltada() || this.ref.cerrada) {
      if (this.operacion.soltada() && e.destino === 'aplicado')
        this.notificaciones.mostrar('La requisición que usted cerró sí quedó registrada.');
      return;
    }
    if (e.destino === 'por-confirmar') return;
    const r = e.resultado;
    if (r.ok) {
      this.terminar(r.valor);
      return;
    }
    // «Ya estaba registrada»: un envío anterior sí llegó. Es un éxito, no un error.
    if (esYaRegistrada(r.error.codigo)) {
      const leida = await this.api.obtener(this.requisicionId);
      if (leida.ok) this.terminar(leida.valor);
      else {
        this.notificaciones.mostrar('La requisición quedó registrada');
        this.ref.cerrar(false);
      }
      return;
    }
    this.error.set(r.error);
  }

  private terminar(r: Requisicion): void {
    this.notificaciones.mostrar(`Requisición ${r.folio} registrada`);
    this.lineas.set([]);
    this.ref.cerrar(r);
  }
}
