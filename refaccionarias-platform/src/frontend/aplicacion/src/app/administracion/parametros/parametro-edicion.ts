import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import type { ErrorUi } from '@nucleo/administracion';
import { ControlServicio, NivelDeParametro, Parametro, ValorDeParametro } from '@nucleo/control';
import { IntentoLogico } from '@nucleo/control';
import {
  Aviso,
  Boton,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { confirmar } from '../compartido/confirmacion';
import { ETIQUETA_NIVEL, textoDeValor } from '../compartido/etiquetas';
import {
  OpcionDeReferencia,
  REFERENCIAS_CONOCIDAS,
  ReferenciasServicio,
  TEXTO_DE_REFERENCIA,
} from '../compartido/referencias.servicio';
import { validarValorDeParametro, valorComoTexto } from './validacion';
import { CambiosDeConfiguracion } from '../falta-para-vender';

/**
 * Edición de un parámetro por nivel (IT-020, alcance 5; SPEC-CORE-002 §5.1, CP-CORE-54): muestra el
 * valor efectivo y su nivel, y deja editar o quitar la excepción en cada nivel permitido. El nivel se
 * aplica a la organización, la empresa o la sucursal **de la sesión**: nunca se manda un identificador.
 * El nivel organización solo se muestra (D-20).
 * Valida tipo y rango antes de enviar; un 409 por versión pide recargar. Se cierra con `true` si algo cambió.
 */
@Component({
  selector: 'app-parametro-edicion',
  imports: [Aviso, Boton],
  template: `
    <div class="formulario">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          @if (e.recargar) {
            <button uiBoton type="button" data-recargar [disabled]="ocupado()" (click)="recargar()">
              Recargar
            </button>
          }
        </ui-aviso>
      }
      <p class="texto">{{ p().descripcion }}</p>
      <dl class="datos" data-datos>
        <div>
          <dt>Código</dt>
          <dd class="codigo">{{ p().codigo }}</dd>
        </div>
        <div>
          <dt>Valor efectivo</dt>
          <dd data-efectivo>{{ nombreDe(p().valorEfectivo) }}</dd>
        </div>
        <div>
          <dt>Nivel del valor efectivo</dt>
          <dd data-nivel-efectivo>{{ nivelEfectivo() }}</dd>
        </div>
        <div>
          <dt>Valor por omisión</dt>
          <dd>{{ nombreDe(p().valorPorOmision) }}</dd>
        </div>
      </dl>

      @for (n of p().nivelesPermitidos; track n) {
        <section class="seccion" [attr.aria-labelledby]="'nivel-' + n" [attr.data-nivel]="n">
          <h3 [id]="'nivel-' + n">{{ etiquetaNivel(n) }}</h3>
          <p class="texto" [attr.data-valor-nivel]="n">
            @if (valorEn(n); as v) {
              Excepción: {{ nombreDe(v.valor) }}
            } @else {
              Sin excepción en este nivel.
            }
          </p>
          @if (seOfrece(n)) {
            <div class="campo-nativo">
              <label [for]="'valor-' + n">Valor para {{ etiquetaNivel(n).toLowerCase() }}</label>
              @if (p().referencia) {
                @if (opcionesDe(n).length > 0 || texto(n) !== '') {
                  <select
                    [id]="'valor-' + n"
                    data-referencia
                    [attr.aria-invalid]="errores()[n] ? 'true' : null"
                    (change)="escribir(n, $event)"
                  >
                    <option value="" [selected]="texto(n) === ''">Elige…</option>
                    @for (o of opcionesDe(n); track o.id) {
                      <option [value]="o.id" [selected]="texto(n) === o.id">{{ o.nombre }}</option>
                    }
                    @if (texto(n) !== '' && !conoce(n, texto(n))) {
                      <option [value]="texto(n)" selected data-sin-nombre>
                        Valor guardado: {{ nombreDe(texto(n)) }}
                      </option>
                    }
                  </select>
                }
                @if (opcionesDe(n).length === 0) {
                  <p class="ayuda" data-sin-opciones>{{ sinOpciones() }}</p>
                }
              } @else {
                @switch (p().tipo) {
                  @case ('logico') {
                    <select
                      [id]="'valor-' + n"
                      [attr.aria-invalid]="errores()[n] ? 'true' : null"
                      (change)="escribir(n, $event)"
                    >
                      <option value="" [selected]="texto(n) === ''">Elige…</option>
                      <option value="true" [selected]="texto(n) === 'true'">Sí</option>
                      <option value="false" [selected]="texto(n) === 'false'">No</option>
                    </select>
                  }
                  @case ('lista') {
                    <select
                      [id]="'valor-' + n"
                      [attr.aria-invalid]="errores()[n] ? 'true' : null"
                      (change)="escribir(n, $event)"
                    >
                      <option value="" [selected]="texto(n) === ''">Elige…</option>
                      @for (o of p().opciones ?? []; track o) {
                        <option [value]="o" [selected]="texto(n) === o">{{ o }}</option>
                      }
                    </select>
                  }
                  @default {
                    <input
                      [id]="'valor-' + n"
                      [type]="p().tipo === 'texto' ? 'text' : 'number'"
                      [attr.step]="p().tipo === 'entero' ? 1 : 'any'"
                      [attr.min]="p().minimo ?? null"
                      [attr.max]="p().maximo ?? null"
                      [attr.aria-invalid]="errores()[n] ? 'true' : null"
                      [attr.aria-describedby]="errores()[n] ? 'error-' + n : null"
                      [value]="texto(n)"
                      (input)="escribir(n, $event)"
                    />
                  }
                }
              }
              @if (errores()[n]; as e) {
                <p class="ayuda" [id]="'error-' + n" role="alert" data-error-valor>{{ e }}</p>
              } @else if (rango()) {
                <p class="ayuda">{{ rango() }}</p>
              }
            </div>
            <div class="acciones">
              @if (valorEn(n)) {
                <button
                  uiBoton
                  type="button"
                  data-quitar
                  [disabled]="ocupado()"
                  (click)="quitar(n)"
                >
                  Quitar excepción
                </button>
              }
              <button
                uiBoton
                type="button"
                variante="primario"
                data-guardar
                [disabled]="ocupado()"
                (click)="guardar(n)"
              >
                Guardar en {{ etiquetaNivel(n).toLowerCase() }}
              </button>
            </div>
          } @else {
            <p class="ayuda" data-nivel-cerrado>
              Este valor rige para toda la organización: cambiarlo o quitarlo exige permiso con
              alcance de organización y no se hace desde la aplicación. Configura el valor de tu
              empresa o sucursal.
            </p>
          }
        </section>
      }
      <div class="acciones">
        <button uiBoton type="button" (click)="cerrar()">Cerrar</button>
      </div>
    </div>
  `,
  styleUrls: ['../compartido/estilos.css', '../compartido/estilos-control.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ParametroEdicion {
  private readonly api = inject(ControlServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly cambios = inject(CambiosDeConfiguracion);
  private readonly referencias = inject(ReferenciasServicio);
  private readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  protected readonly p = signal<Parametro>(inject(DATOS_SUPERPOSICION) as Parametro);
  /** Un intento por nivel: la clave se reutiliza en los reintentos y cambia con otra operación. */
  private readonly intentos = new Map<NivelDeParametro, IntentoLogico>();
  private cambio = false;

  /** Lo escrito en cada nivel, como texto. */
  private readonly escritos = signal<Partial<Record<NivelDeParametro, string>>>({});
  protected readonly errores = signal<Partial<Record<NivelDeParametro, string>>>({});
  protected readonly error = signal<ErrorUi | null>(null);
  protected readonly ocupado = signal(false);
  /** Lo que ofrece el módulo dueño del registro, por nivel; solo si el parámetro apunta a uno (IT-062). */
  private readonly opciones = signal<
    Partial<Record<NivelDeParametro, readonly OpcionDeReferencia[]>>
  >({});
  /** Niveles cuya consulta de opciones falló: un nombre que falta no significa entonces que ya no esté. */
  private readonly fallidos = signal<ReadonlySet<NivelDeParametro>>(new Set());

  protected readonly nivelEfectivo = computed(
    () => ETIQUETA_NIVEL[this.p().nivelEfectivo] ?? this.p().nivelEfectivo,
  );
  protected readonly rango = computed(() => {
    const { minimo, maximo, tipo } = this.p();
    if (tipo !== 'entero' && tipo !== 'decimal') return '';
    if (minimo != null && maximo != null) return `Entre ${minimo} y ${maximo}.`;
    if (minimo != null) return `Mínimo ${minimo}.`;
    if (maximo != null) return `Máximo ${maximo}.`;
    return '';
  });

  constructor() {
    const clave = this.p().referencia;
    if (clave) {
      for (const n of this.p().nivelesPermitidos) {
        void this.referencias.opcionesDeParametro(this.p().codigo, n).then((r) => {
          if (r.ok) this.opciones.update((o) => ({ ...o, [n]: r.valor.datos }));
          else this.fallidos.update((f) => new Set([...f, n]));
        });
      }
    }
  }

  /**
   * D-20 (DEC-207, opción 1; CP-CORE-60): el nivel organización no se ofrece. La sesión no dice con
   * qué alcance se tiene `core.parametro.editar` y ningún rol asignable desde la aplicación llega a
   * la organización; el servidor responde 403 `core.permiso.denegado`.
   */
  protected seOfrece(n: NivelDeParametro): boolean {
    return n !== 'organizacion';
  }

  protected opcionesDe(n: NivelDeParametro): readonly OpcionDeReferencia[] {
    return this.opciones()[n] ?? [];
  }

  protected conoce(n: NivelDeParametro, id: string): boolean {
    return this.opcionesDe(n).some((o) => o.id === id);
  }

  /** El nombre de lo elegido; si no se tiene, un texto que lo explica, nunca el identificador. */
  protected nombreDe(valor: unknown): string {
    const p = this.p();
    if (p.referencia && typeof valor === 'string') {
      if (valor === '') return 'Sin elegir';
      for (const lista of Object.values(this.opciones())) {
        const o = lista?.find((x) => x.id === valor);
        if (o) return o.nombre;
      }
      if (this.fallidos().size > 0) return TEXTO_DE_REFERENCIA.sinLeer;
      return p.nivelesPermitidos.every((n) => this.opciones()[n] !== undefined)
        ? TEXTO_DE_REFERENCIA.noDisponible
        : TEXTO_DE_REFERENCIA.consultando;
    }
    return textoDeValor(valor);
  }

  protected sinOpciones(): string {
    const conocida = REFERENCIAS_CONOCIDAS[this.p().referencia ?? ''];
    return conocida
      ? `Todavía no hay ${conocida.objeto} que elegir. Créalo primero en ${conocida.donde}.`
      : 'Todavía no hay nada que elegir para este parámetro.';
  }

  protected etiquetaNivel(n: NivelDeParametro): string {
    return ETIQUETA_NIVEL[n];
  }

  protected textoDe(v: unknown): string {
    return textoDeValor(v);
  }

  protected valorEn(n: NivelDeParametro): ValorDeParametro | undefined {
    return this.p().valores.find((v) => v.nivel === n);
  }

  /** Lo escrito en el nivel o, si no se ha tocado, el valor que ya tiene (o el efectivo). */
  protected texto(n: NivelDeParametro): string {
    const escrito = this.escritos()[n];
    if (escrito !== undefined) return escrito;
    const propio = this.valorEn(n);
    return valorComoTexto(propio ? propio.valor : this.p().valorEfectivo);
  }

  protected escribir(n: NivelDeParametro, evento: Event): void {
    const valor = (evento.target as HTMLInputElement | HTMLSelectElement).value;
    this.escritos.update((e) => ({ ...e, [n]: valor }));
    this.errores.update((e) => ({ ...e, [n]: undefined }));
  }

  protected cerrar(): void {
    this.ref.cerrar(this.cambio);
  }

  private intento(n: NivelDeParametro): IntentoLogico {
    let i = this.intentos.get(n);
    if (!i) {
      i = new IntentoLogico();
      this.intentos.set(n, i);
    }
    return i;
  }

  protected async guardar(n: NivelDeParametro): Promise<void> {
    if (this.ocupado()) return;
    const v = validarValorDeParametro(this.p(), this.texto(n));
    if ('error' in v) {
      this.errores.update((e) => ({ ...e, [n]: v.error }));
      return;
    }
    await this.enviar(n, v.valor);
  }

  protected async quitar(n: NivelDeParametro): Promise<void> {
    if (this.ocupado()) return;
    const acepta = await confirmar(this.superposicion, {
      titulo: 'Quitar excepción',
      mensaje: `Se quitará el valor propio de ${this.etiquetaNivel(n).toLowerCase()} y el parámetro volverá a tomar el valor del nivel superior o el de omisión.`,
      textoConfirmar: 'Quitar excepción',
      destructiva: true,
    });
    if (!acepta) return;
    await this.enviar(n, null);
  }

  private async enviar(n: NivelDeParametro, valor: unknown): Promise<void> {
    this.error.set(null);
    this.ocupado.set(true);
    const version = this.valorEn(n)?.version;
    const cuerpo = { nivel: n, valor, ...(version === undefined ? {} : { version }) };
    const r = await this.intento(n).ejecutar(cuerpo, (clave) =>
      this.api.editarParametro(this.p().codigo, cuerpo, clave),
    );
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.cambio = true;
    this.p.set(r.valor);
    this.escritos.update((e) => ({ ...e, [n]: undefined }));
    this.notificaciones.mostrar(valor === null ? 'Excepción quitada' : 'Parámetro guardado');
    this.cambios.avisar();
  }

  /** Tras un 409 de versión: vuelve a leer el parámetro, descarta lo escrito y toma la versión vigente. */
  protected async recargar(): Promise<void> {
    this.ocupado.set(true);
    const r = await this.api.listarParametros({
      pagina: 1,
      tamano: 200,
      modulo: this.p().modulo,
    });
    this.ocupado.set(false);
    const fresco = r.ok ? r.valor.datos.find((x) => x.codigo === this.p().codigo) : undefined;
    if (r.ok && fresco) {
      this.p.set(fresco);
      this.escritos.set({});
      this.errores.set({});
      this.error.set(null);
      this.cambio = true;
    } else if (!r.ok) this.error.set(r.error);
    else
      this.error.set({
        clase: 'no-existe',
        mensaje: 'No existe o no tienes acceso.',
        recargar: false,
      });
  }
}
