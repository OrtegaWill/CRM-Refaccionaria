import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { CatalogoServicio } from '@nucleo/catalogo';
import type {
  Clasificacion,
  DatosDeAltaUrgente,
  ErrorDeApi,
  Impuesto,
  RespuestaDeAltaUrgente,
  ResultadoApi,
} from '@nucleo/catalogo';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
  operacionEnDialogo,
} from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';
import { confirmar } from '../administracion/compartido/confirmacion';
import { aImporte } from '../ter-cat/comun';
import { PERMISOS_CAT } from '../ter-cat/permisos';

export const PERMISO_ALTA_URGENTE = 'cat.producto.alta_urgente';

export interface DatosDeAltaUrgenteEnDialogo {
  /** Lo que se buscó y no se encontró. */
  readonly texto: string;
  /** La lista de la venta, si el ticket ya la dijo (DEC-264: sin selector). Sin ella el servidor usa la de mostrador (DEC-268). */
  readonly lista: { readonly id: string; readonly conImpuesto: boolean } | null;
}

/** Lo ya capturado, para el alta normal cuando no hay enlace con la central. */
export interface DatosDeAltaNormal {
  readonly codigo: string;
  readonly nombre: string;
  readonly categoriaId: string | null;
  readonly marcaId: string | null;
  readonly unidadMedidaId: string | null;
  readonly impuestoIds: readonly string[];
  /** Lo que el alta normal admite además: código de barras y costo (este, solo con permiso). */
  readonly codigoBarras: string;
  readonly costo: string;
  /** El alta normal no los admite: se enseñan para copiarlos. */
  readonly precio: string;
  readonly nota: string;
}

export type ResultadoDeAltaUrgente =
  | {
      readonly tipo: 'usar';
      readonly concepto: { conceptoId: string; codigo: string; nombre: string };
    }
  | { readonly tipo: 'alta-normal'; readonly inicial: DatosDeAltaNormal };

/**
 * Alta urgente en mostrador (IT-547; SPEC-CAT-003 §5 y §7): la pieza que llegó y no está en el catálogo se da de alta con
 * su precio para venderla ya; queda «por revisar» y la oficina la corrige.
 *
 * - **Lo capturado no se pierde** (L27): con la respuesta perdida el envío queda congelado y «Reintentar» manda lo mismo con
 *   la misma clave; un rechazo deja todo escrito. Cerrar con algo capturado pregunta antes.
 * - El costo solo existe para quien tiene `cat.costo.consultar`: sin el permiso ni se ve ni se manda.
 * - Empresa y sucursal salen de la sesión. Bajo el costo, el 428 lo atiende el interceptor de autorización.
 */
type CampoConError =
  | 'codigo'
  | 'codigoBarras'
  | 'nombre'
  | 'unidad'
  | 'categoria'
  | 'marca'
  | 'impuestos'
  | 'precio'
  | 'costo'
  | 'nota';

/** Nombres de `detalle[].campo` del servidor que tienen un campo en pantalla (más `codigos[n].…`). */
const CAMPO_DEL_SERVIDOR: Readonly<Record<string, CampoConError>> = {
  codigo: 'codigo',
  codigos: 'codigoBarras',
  nombre: 'nombre',
  unidadMedidaId: 'unidad',
  categoriaId: 'categoria',
  marcaId: 'marca',
  impuestoIds: 'impuestos',
  'precio.importe': 'precio',
  costoReferencia: 'costo',
  nota: 'nota',
};

@Component({
  selector: 'app-alta-urgente',
  imports: [Aviso, Boton, Campo, Selector],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (sinConfirmar()) {
        <ui-aviso tono="advertencia" data-sin-confirmar>
          No sabemos si la pieza quedó dada de alta. Reintente: se manda lo mismo y no se duplica.
        </ui-aviso>
      } @else if (error(); as e) {
        <ui-aviso [tono]="e.clase === 'autorizacion' ? 'advertencia' : 'peligro'" data-error>
          {{ e.mensaje }}
          @if (existenteId()) {
            <button uiBoton type="button" data-agregar-existente (click)="agregarExistente()">
              Agregar el existente
            </button>
          }
          @if (ofreceAltaNormal()) {
            <button uiBoton type="button" data-alta-normal (click)="altaNormal()">
              Dar de alta en el catálogo
            </button>
          }
        </ui-aviso>
      }
      @if (errorDeCarga(); as c) {
        <ui-aviso tono="peligro" data-error-carga>
          {{ c }}
          <button uiBoton type="button" data-reintentar-carga (click)="cargar()">Reintentar</button>
        </ui-aviso>
      }
      <ui-campo
        etiqueta="Código"
        [(valor)]="codigo"
        [error]="errores().codigo ?? null"
        [deshabilitado]="congelado()"
      />
      <ui-campo
        etiqueta="Código de barras (opcional)"
        [(valor)]="codigoBarras"
        [error]="errores().codigoBarras ?? null"
        [deshabilitado]="congelado()"
      />
      <ui-campo
        etiqueta="Nombre"
        [(valor)]="nombre"
        [error]="errores().nombre ?? null"
        [deshabilitado]="congelado()"
      />
      <ui-selector
        etiqueta="Unidad de medida"
        marcador="Elija la unidad"
        [opciones]="unidades()"
        [error]="errores().unidad ?? null"
        [deshabilitado]="congelado()"
        [(valor)]="unidadId"
      />
      <ui-selector
        etiqueta="Categoría"
        marcador="Elija la categoría"
        [opciones]="categorias()"
        [buscable]="true"
        [error]="errores().categoria ?? null"
        [deshabilitado]="congelado()"
        [(valor)]="categoriaId"
      />
      <ui-selector
        etiqueta="Marca (opcional)"
        marcador="Sin marca"
        [opciones]="marcas()"
        [buscable]="true"
        [error]="errores().marca ?? null"
        [deshabilitado]="congelado()"
        [(valor)]="marcaId"
      />
      <fieldset class="seccion" data-impuestos>
        <legend class="titulo-seccion">Impuestos</legend>
        @for (i of impuestos(); track i.id) {
          <label class="casilla-fila">
            <input
              class="casilla"
              type="checkbox"
              [attr.data-impuesto]="i.clave"
              [checked]="impuestoIds().includes(i.id)"
              [disabled]="congelado()"
              (change)="alternarImpuesto(i.id, $any($event.target).checked)"
            />
            {{ i.nombre }} ({{ i.tasa }} %)
          </label>
        }
        @if (errores().impuestos; as m) {
          <p class="ayuda" role="alert" data-error-impuestos>{{ m }}</p>
        }
      </fieldset>
      <ui-campo
        [etiqueta]="etiquetaDelPrecio"
        [(valor)]="precio"
        [error]="errores().precio ?? null"
        [deshabilitado]="congelado()"
      />
      @if (puedeVerCosto()) {
        <ui-campo
          etiqueta="Costo de referencia (opcional)"
          [(valor)]="costo"
          [error]="errores().costo ?? null"
          [deshabilitado]="congelado()"
        />
      }
      <ui-campo
        etiqueta="Nota: qué llegó y de quién"
        [(valor)]="nota"
        [error]="errores().nota ?? null"
        [deshabilitado]="congelado()"
      />
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.intentarCerrar()">
          Cancelar
        </button>
        <button
          uiBoton
          type="submit"
          variante="primario"
          data-guardar
          [disabled]="operacion.enVuelo()"
        >
          {{ sinConfirmar() ? 'Reintentar' : 'Dar de alta y agregar' }}
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AltaUrgente {
  private readonly api = inject(CatalogoServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  protected readonly ref = inject<RefSuperposicion<ResultadoDeAltaUrgente>>(RefSuperposicion);
  private readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeAltaUrgenteEnDialogo;
  private readonly envio = new EnvioCongelado<null, ResultadoApi<RespuestaDeAltaUrgente>>();

  protected readonly operacion = operacionEnDialogo(this.ref, {
    confirmarCierre: () =>
      confirmar(this.superposicion, {
        titulo: 'Cerrar sin confirmar',
        mensaje:
          'La pieza pudo quedar dada de alta. Antes de repetirla, búsquela en la venta o en el catálogo.',
        textoConfirmar: 'Cerrar',
        destructiva: true,
      }),
    sinRespuesta: () => this.envio.porConfirmar(),
    alDescartar: () =>
      !this.hayCaptura() ||
      confirmar(this.superposicion, {
        titulo: 'Descartar el alta',
        mensaje: 'Se pierde lo que usted escribió.',
        textoConfirmar: 'Descartar',
        destructiva: true,
      }),
  });

  // Con espacios es una descripción, no un código.
  private readonly esCodigo = !/\s/.test(this.datos.texto);
  protected readonly codigo = signal(this.esCodigo ? this.datos.texto : '');
  protected readonly codigoBarras = signal('');
  protected readonly nombre = signal(this.esCodigo ? '' : this.datos.texto);
  protected readonly unidadId = signal<string | null>(null);
  protected readonly categoriaId = signal<string | null>(null);
  protected readonly marcaId = signal<string | null>(null);
  protected readonly impuestoIds = signal<readonly string[]>([]);
  protected readonly precio = signal('');
  protected readonly costo = signal('');
  protected readonly nota = signal('');

  protected readonly unidades = signal<OpcionSelector[]>([]);
  protected readonly categorias = signal<OpcionSelector[]>([]);
  protected readonly marcas = signal<OpcionSelector[]>([]);
  protected readonly impuestos = signal<readonly Impuesto[]>([]);
  protected readonly errorDeCarga = signal<string | null>(null);

  protected readonly errores = signal<Partial<Record<CampoConError, string>>>({});
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly existenteId = signal<string | null>(null);
  protected readonly sinConfirmar = this.envio.porConfirmar;
  protected readonly congelado = computed(
    () => this.operacion.enVuelo() || this.envio.porConfirmar(),
  );
  protected readonly puedeVerCosto = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_CAT.consultarCosto),
  );
  protected readonly ofreceAltaNormal = computed(
    () =>
      this.error()?.codigo === 'cat.alta_urgente.sin_central' &&
      tienePermiso(this.sesion.permisos(), PERMISOS_CAT.administrarConceptos),
  );
  protected readonly etiquetaDelPrecio = !this.datos.lista
    ? 'Precio de venta (lista de mostrador)'
    : `Precio de venta (${this.datos.lista.conImpuesto ? 'con impuestos incluidos' : 'sin impuestos'})`;

  constructor() {
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    this.errorDeCarga.set(null);
    const p = { pagina: 1, tamano: 200, activo: true };
    const [c, m, u, i] = await Promise.all([
      this.api.listarClasificacion('categorias', p),
      this.api.listarClasificacion('marcas', p),
      this.api.listarClasificacion('unidades', p),
      this.api.listarImpuestos(p),
    ]);
    if (this.ref.cerrada) return;
    const opciones = (x: readonly Clasificacion[]) =>
      x.filter((y) => y.activo).map((y) => ({ valor: y.id, etiqueta: y.nombre }));
    if (c.ok) this.categorias.set(opciones(c.valor.datos));
    if (m.ok) this.marcas.set(opciones(m.valor.datos));
    if (u.ok) this.unidades.set(opciones(u.valor.datos));
    if (i.ok) this.impuestos.set(i.valor.datos.filter((x) => x.activo));
    const fallo = [c, m, u, i].find((x) => !x.ok);
    if (fallo && !fallo.ok) this.errorDeCarga.set(fallo.error.mensaje);
  }

  private hayCaptura(): boolean {
    // Lo que vino de la búsqueda no lo escribió nadie aquí: no cuenta mientras no cambie.
    return (
      this.codigo() !== (this.esCodigo ? this.datos.texto : '') ||
      this.nombre() !== (this.esCodigo ? '' : this.datos.texto) ||
      this.unidadId() !== null ||
      this.marcaId() !== null ||
      this.impuestoIds().length > 0 ||
      this.precio() !== '' ||
      this.nota() !== '' ||
      this.costo() !== '' ||
      this.codigoBarras() !== '' ||
      this.categoriaId() !== null
    );
  }

  protected alternarImpuesto(id: string, marcado: boolean): void {
    this.impuestoIds.update((l) =>
      marcado ? (l.includes(id) ? l : [...l, id]) : l.filter((x) => x !== id),
    );
  }

  /** El cuerpo, o `null` con los errores puestos en sus campos. */
  private armar(): DatosDeAltaUrgente | null {
    const codigo = this.codigo().trim();
    const nombre = this.nombre().trim();
    const nota = this.nota().trim();
    const unidadMedidaId = this.unidadId();
    const categoriaId = this.categoriaId();
    const importe = aImporte(this.precio());
    const conCosto = this.puedeVerCosto() && this.costo().trim() !== '';
    const costo = conCosto ? aImporte(this.costo()) : null;
    const mal = 'Escriba un importe con punto decimal y hasta dos decimales.';
    const errores = {
      ...(codigo ? {} : { codigo: 'Escriba el código.' }),
      ...(nombre ? {} : { nombre: 'Escriba el nombre.' }),
      ...(unidadMedidaId ? {} : { unidad: 'Elija la unidad de medida.' }),
      ...(categoriaId ? {} : { categoria: 'Elija la categoría.' }),
      ...(this.impuestoIds().length ? {} : { impuestos: 'Marque al menos un impuesto.' }),
      ...(importe === null ? { precio: mal } : {}),
      ...(conCosto && costo === null ? { costo: mal } : {}),
      ...(nota ? {} : { nota: 'Escriba qué llegó y de quién.' }),
    };
    this.errores.set(errores);
    if (Object.keys(errores).length || !unidadMedidaId || !categoriaId) return null;
    const lista = this.datos.lista?.id;
    const barras = this.codigoBarras().trim();
    const marcaId = this.marcaId();
    return {
      codigo,
      nombre,
      unidadMedidaId,
      categoriaId,
      ...(marcaId ? { marcaId } : {}),
      impuestoIds: this.impuestoIds(),
      ...(barras ? { codigos: [{ codigo: barras, tipo: 'barras' as const }] } : {}),
      precio: { ...(lista ? { listaPrecioId: lista } : {}), importe: importe as number },
      ...(costo !== null ? { costoReferencia: costo } : {}),
      nota,
    };
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.operacion.enVuelo()) return;
    let escritura;
    if (this.envio.porConfirmar()) {
      escritura = () => this.envio.reintentar();
    } else {
      this.error.set(null);
      this.existenteId.set(null);
      const cuerpo = this.armar();
      if (!cuerpo) return;
      escritura = () => this.envio.enviar(null, (k) => this.api.altaUrgente(cuerpo, k));
    }
    const envio = await this.operacion.enviar(escritura);
    if (!envio) return;
    const r = envio.resultado;
    if (this.operacion.soltada()) {
      this.notificaciones.mostrar(
        r.ok
          ? `La pieza ${r.valor.codigo} quedó dada de alta; no se agregó al ticket.`
          : envio.destino === 'por-confirmar'
            ? 'No sabemos si la pieza quedó dada de alta: búsquela antes de repetirla.'
            : `La pieza no se dio de alta. ${r.error.mensaje}`,
      );
      return;
    }
    if (this.ref.cerrada) return;
    if (r.ok) {
      this.notificaciones.mostrar('Pieza dada de alta: queda por revisar.');
      this.usar(r.valor);
      return;
    }
    if (envio.destino === 'por-confirmar') return;
    this.error.set(r.error);
    this.marcarCampos(r.error);
    // El servidor manda el que ya existe en `existente`: `id` por código interno, `conceptoId` por código de barras.
    const x = r.error.cuerpo?.['existente'] as { id?: string; conceptoId?: string } | undefined;
    const id = x?.id ?? x?.conceptoId;
    // En ceros: el servidor perdió la carrera sin saber quién la ganó.
    this.existenteId.set(id && /[1-9a-z]/i.test(id) ? id : null);
  }

  /** Pone en su campo lo que el servidor dice que falló; lo demás queda en el aviso general. */
  private marcarCampos(error: ErrorDeApi): void {
    const detalle = error.cuerpo?.['detalle'];
    if (!Array.isArray(detalle)) return;
    const errores: Partial<Record<CampoConError, string>> = {};
    for (const d of detalle as readonly { campo?: unknown; mensaje?: unknown }[]) {
      if (typeof d?.campo !== 'string' || typeof d.mensaje !== 'string') continue;
      const campo = CAMPO_DEL_SERVIDOR[d.campo.replace(/^codigos\[.*$/, 'codigos')];
      if (campo) errores[campo] = d.mensaje;
    }
    this.errores.set(errores);
  }

  private usar(c: { id: string; codigo: string; nombre: string }): void {
    this.ref.cerrar({
      tipo: 'usar',
      concepto: { conceptoId: c.id, codigo: c.codigo, nombre: c.nombre },
    });
  }

  protected async agregarExistente(): Promise<void> {
    const id = this.existenteId();
    if (!id) return;
    const r = await this.api.obtenerConcepto(id);
    if (this.ref.cerrada) return;
    if (!r.ok) {
      this.error.set(r.error);
    } else if (r.valor.estado !== 'activo') {
      this.existenteId.set(null);
      this.error.set({
        clase: 'regla',
        mensaje: `El concepto ${r.valor.codigo} ya existe, pero no está activo: no se puede vender.`,
        recargar: false,
      });
    } else {
      this.usar(r.valor);
    }
  }

  protected altaNormal(): void {
    this.ref.cerrar({
      tipo: 'alta-normal',
      inicial: {
        codigo: this.codigo().trim(),
        nombre: this.nombre().trim(),
        categoriaId: this.categoriaId(),
        marcaId: this.marcaId(),
        unidadMedidaId: this.unidadId(),
        impuestoIds: this.impuestoIds(),
        codigoBarras: this.codigoBarras().trim(),
        costo: this.puedeVerCosto() ? this.costo().trim() : '',
        precio: this.precio().trim(),
        nota: this.nota().trim(),
      },
    });
  }
}
