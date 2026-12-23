import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { Aviso } from '@ui/aviso/aviso';
import { Boton } from '@ui/boton/boton';
import { Campo } from '@ui/campo/campo';
import { AltasUrgentesServicio } from '../altas-urgentes.servicio';
import type { AltaUrgente, CuerpoDeAdopcion, CuerpoDeUnion } from '../altas-urgentes.tipos';
import {
  MENSAJE_ADOPTADA,
  MENSAJE_CAMPO_VACIO,
  MENSAJE_ELIGE_SUSTITUTO,
  MENSAJE_IMPORTE_NO_VALIDO,
  MENSAJE_NOTA_LARGA,
  MENSAJE_NOTA_OBLIGATORIA,
  MENSAJE_SIN_CONFIRMAR,
  MENSAJE_UNIDA,
  MENSAJE_UNIR_SIN_CHOQUES,
} from '../portal.mensajes';
import { PoliticaDePreciosServicio } from '../politica-de-precios.servicio';
import type { CategoriaDePrecio, ListaDePrecio } from '../politica-de-precios.tipos';

const LARGO_DE_NOTA = 500;
const IMPORTE = /^\d+(\.\d{1,4})?$/;

type Modo = 'adoptar' | 'unir';

/**
 * Adoptar o unir una alta urgente (SPEC-SYN-003 §6 fila «Altas urgentes»; IT-802 e IT-815; `syn.revision.resolver`).
 * Las acciones solo aparecen con `revisionEstado = por_revisar`. «Adoptar» manda solo lo que cambió; «Unir» elige el
 * sustituto solo de `chocaCon` (DEC-265), pide confirmación y exige nota. Con 200, 409 o 422 avisa para releer el
 * detalle: lo capturado no se pierde (el formulario sigue abierto con sus datos, salvo tras un 200).
 */
@Component({
  selector: 'app-portal-resolver-alta',
  imports: [Aviso, Boton, Campo],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: `
    :host {
      display: block;
    }
    form,
    .seleccion {
      display: flex;
      flex-direction: column;
      gap: var(--space-3);
    }
    .seleccion {
      gap: var(--space-1);
    }
    .acciones {
      display: flex;
      flex-wrap: wrap;
      gap: var(--space-3);
    }
    p {
      margin: 0;
    }
    select {
      min-height: 2.75rem;
      padding: var(--space-2);
      border: 1px solid var(--border);
      border-radius: var(--radius-md);
      background: inherit;
      color: inherit;
      font: inherit;
    }
  `,
  template: `
    @if (aviso(); as a) {
      <ui-aviso [tono]="a.tono" data-aviso-resolver>{{ a.texto }}</ui-aviso>
    }
    @if (modo() === null && porRevisar()) {
      <div class="acciones">
        <button uiBoton type="button" data-adoptar (click)="abrir('adoptar')">Adoptar</button>
        <button
          uiBoton
          type="button"
          data-unir
          [attr.aria-disabled]="sinChoques()"
          [attr.aria-describedby]="sinChoques() ? 'portal-resolver-motivo-unir' : null"
          (click)="abrir('unir')"
        >
          Unir
        </button>
      </div>
      @if (sinChoques()) {
        <p id="portal-resolver-motivo-unir" data-motivo-unir>{{ sinChoquesTexto }}</p>
      }
    }
    @if (modo() === 'adoptar') {
      <form
        novalidate
        data-form-adoptar
        (submit)="adoptar($event)"
        (keydown.escape)="cancelar($event)"
      >
        <h3>Adoptar la alta</h3>
        <ui-campo etiqueta="Código" [(valor)]="codigo" [error]="errorCodigo()" />
        <ui-campo etiqueta="Nombre" [(valor)]="nombre" [error]="errorNombre()" />
        <div class="seleccion">
          <label for="portal-resolver-categoria">Categoría</label>
          <select
            id="portal-resolver-categoria"
            data-categoria
            (change)="categoriaId.set($any($event.target).value)"
          >
            @if (!alta().categoriaId) {
              <option value="" [selected]="!categoriaId()">Sin categoría</option>
            }
            @for (c of categoriasVisibles(); track c.id) {
              <option [value]="c.id" [selected]="c.id === categoriaId()">{{ c.nombre }}</option>
            }
          </select>
        </div>
        <div class="seleccion">
          <label for="portal-resolver-lista">Lista de precios</label>
          <select
            id="portal-resolver-lista"
            data-lista
            (change)="listaId.set($any($event.target).value)"
          >
            <option value="" [selected]="!listaId()">Lista por omisión</option>
            @for (l of listasVisibles(); track l.id) {
              <option [value]="l.id" [selected]="l.id === listaId()">{{ l.nombre }}</option>
            }
          </select>
        </div>
        <ui-campo
          etiqueta="Precio"
          marcador="1250.50"
          [(valor)]="importe"
          [error]="errorImporte()"
        />
        <ui-campo etiqueta="Nota (opcional)" [(valor)]="nota" [error]="errorNota()" />
        <div class="acciones">
          <button
            uiBoton
            type="submit"
            data-confirmar-adopcion
            [attr.aria-disabled]="!puedeEnviar()"
          >
            {{ enviando() ? 'Enviando…' : 'Adoptar alta' }}
          </button>
          <button
            uiBoton
            type="button"
            variante="fantasma"
            data-cancelar
            [attr.aria-disabled]="enviando()"
            (click)="cancelar()"
          >
            Cancelar
          </button>
        </div>
      </form>
    }
    @if (modo() === 'unir') {
      <form novalidate data-form-unir (submit)="unir($event)" (keydown.escape)="cancelar($event)">
        <h3>Unir la alta a un concepto existente</h3>
        <div class="seleccion">
          <label for="portal-resolver-sustituto">Concepto con el que se une</label>
          <select
            id="portal-resolver-sustituto"
            data-sustituto
            [attr.aria-invalid]="errorSustituto() ? 'true' : null"
            [attr.aria-describedby]="errorSustituto() ? 'portal-resolver-sustituto-error' : null"
            [disabled]="confirmando()"
            (change)="sustitutoId.set($any($event.target).value)"
          >
            <option value="" [selected]="!sustitutoId()">Elige un concepto</option>
            @for (c of choques(); track c.conceptoId) {
              <option [value]="c.conceptoId" [selected]="c.conceptoId === sustitutoId()">
                {{ c.codigo }} · {{ c.nombre }}
              </option>
            }
          </select>
          @if (errorSustituto(); as e) {
            <span id="portal-resolver-sustituto-error" role="alert">{{ e }}</span>
          }
        </div>
        <ui-campo
          etiqueta="Nota de la unión"
          [(valor)]="nota"
          [error]="errorNota()"
          [deshabilitado]="confirmando()"
        />
        <ui-campo
          etiqueta="Código nuevo (opcional)"
          [(valor)]="codigo"
          [error]="errorCodigo()"
          [deshabilitado]="confirmando()"
        />
        @if (confirmando()) {
          <p data-confirmacion role="alert">
            Se unirá la alta {{ alta().codigo }} · {{ alta().nombre }} con
            {{ nombreDelSustituto() }}. Esto no se puede deshacer.
          </p>
        }
        <div class="acciones">
          @if (confirmando()) {
            <button
              uiBoton
              type="submit"
              variante="destructivo"
              data-confirmar-union
              [attr.aria-disabled]="!puedeEnviar()"
            >
              {{ enviando() ? 'Enviando…' : 'Confirmar unión' }}
            </button>
            <button
              uiBoton
              type="button"
              variante="fantasma"
              data-volver
              [attr.aria-disabled]="enviando()"
              (click)="volver()"
            >
              Volver
            </button>
          } @else {
            <button uiBoton type="submit" data-revisar-union>Revisar unión</button>
          }
          <button
            uiBoton
            type="button"
            variante="fantasma"
            data-cancelar
            [attr.aria-disabled]="enviando()"
            (click)="cancelar()"
          >
            Cancelar
          </button>
        </div>
      </form>
    }
  `,
})
export class ResolverAltaUrgente {
  private readonly servicio = inject(AltasUrgentesServicio);
  private readonly precios = inject(PoliticaDePreciosServicio);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);

  /** El detalle leído; cambia al releer sin recrear este componente. */
  readonly alta = input.required<AltaUrgente>();
  /** 200, 409 o 422: el detalle se vuelve a leer. */
  readonly releer = output<void>();
  /** 200: la lista también se relee. */
  readonly resuelta = output<void>();

  protected readonly sinChoquesTexto = MENSAJE_UNIR_SIN_CHOQUES;
  protected readonly modo = signal<Modo | null>(null);
  protected readonly aviso = signal<{
    tono: 'correcto' | 'advertencia' | 'peligro';
    texto: string;
  } | null>(null);
  protected readonly enviando = signal(false);
  protected readonly confirmando = signal(false);

  protected readonly codigo = signal('');
  protected readonly nombre = signal('');
  protected readonly categoriaId = signal('');
  protected readonly listaId = signal('');
  protected readonly importe = signal('');
  protected readonly nota = signal('');
  protected readonly sustitutoId = signal('');
  protected readonly errorCodigo = signal<string | null>(null);
  protected readonly errorNombre = signal<string | null>(null);
  protected readonly errorImporte = signal<string | null>(null);
  protected readonly errorNota = signal<string | null>(null);
  protected readonly errorSustituto = signal<string | null>(null);

  private readonly listas = signal<readonly ListaDePrecio[]>([]);
  private readonly categorias = signal<readonly CategoriaDePrecio[]>([]);
  private cargadasPara: string | null = null;

  protected readonly porRevisar = computed(() => this.alta().revisionEstado === 'por_revisar');
  /** Un solo renglón por concepto aunque choque por código y por código de barras. */
  protected readonly choques = computed(() => {
    const vistos = new Set<string>();
    return this.alta().chocaCon.filter(
      (c) => !vistos.has(c.conceptoId) && vistos.add(c.conceptoId),
    );
  });
  protected readonly sinChoques = computed(() => this.choques().length === 0);
  protected readonly puedeEnviar = computed(() => this.porRevisar() && !this.enviando());
  protected readonly categoriasVisibles = computed(() => {
    const a = this.alta();
    const lista = this.categorias();
    return a.categoriaId && !lista.some((c) => c.id === a.categoriaId)
      ? [{ id: a.categoriaId, nombre: a.categoriaNombre ?? a.categoriaId, padreId: null }, ...lista]
      : lista;
  });
  protected readonly listasVisibles = computed(() => {
    const original = this.alta().precio?.listaPrecioId;
    const lista = this.listas();
    return original && !lista.some((l) => l.id === original)
      ? [{ id: original, nombre: original, activa: true }, ...lista]
      : lista;
  });

  protected nombreDelSustituto(): string {
    const c = this.choques().find((x) => x.conceptoId === this.sustitutoId());
    return c ? `${c.codigo} · ${c.nombre}` : '';
  }

  protected abrir(modo: Modo): void {
    if (modo === 'unir' && this.sinChoques()) return;
    const a = this.alta();
    this.aviso.set(null);
    this.limpiarErrores();
    this.confirmando.set(false);
    this.nota.set('');
    if (modo === 'adoptar') {
      this.codigo.set(a.codigo);
      this.nombre.set(a.nombre);
      this.categoriaId.set(a.categoriaId ?? '');
      this.listaId.set(a.precio?.listaPrecioId ?? '');
      this.importe.set(a.precio ? String(a.precio.importe) : '');
      void this.cargarCatalogos(a.empresaId);
    } else {
      this.codigo.set('');
      this.sustitutoId.set('');
    }
    this.modo.set(modo);
    setTimeout(() => this.enfocar('form select, form input'));
  }

  protected cancelar(evento?: Event): void {
    evento?.stopPropagation();
    const modo = this.modo();
    if (!modo || this.enviando()) return;
    this.modo.set(null);
    this.confirmando.set(false);
    setTimeout(() => this.enfocar(modo === 'adoptar' ? '[data-adoptar]' : '[data-unir]'));
  }

  protected volver(): void {
    if (this.enviando()) return;
    this.confirmando.set(false);
    setTimeout(() => this.enfocar('form select, form input'));
  }

  private async cargarCatalogos(empresaId: string): Promise<void> {
    if (this.cargadasPara === empresaId) return;
    this.cargadasPara = empresaId;
    const [l, c] = await Promise.all([
      this.precios.listas(empresaId),
      this.precios.categorias(empresaId),
    ]);
    if (l.ok) this.listas.set(l.valor.filter((x) => x.activa));
    if (c.ok) this.categorias.set(c.valor);
  }

  private limpiarErrores(): void {
    this.errorCodigo.set(null);
    this.errorNombre.set(null);
    this.errorImporte.set(null);
    this.errorNota.set(null);
    this.errorSustituto.set(null);
  }

  /** Solo lo que cambió respecto del detalle leído; `null` si algo no es válido. */
  private cuerpoDeAdopcion(): CuerpoDeAdopcion | null {
    const a = this.alta();
    this.limpiarErrores();
    const codigo = this.codigo().trim();
    const nombre = this.nombre().trim();
    const importe = this.importe().trim();
    const nota = this.nota().trim();
    let bien = true;
    if (!codigo) {
      this.errorCodigo.set(MENSAJE_CAMPO_VACIO);
      bien = false;
    }
    if (!nombre) {
      this.errorNombre.set(MENSAJE_CAMPO_VACIO);
      bien = false;
    }
    if (importe && !IMPORTE.test(importe)) {
      this.errorImporte.set(MENSAJE_IMPORTE_NO_VALIDO);
      bien = false;
    }
    if (nota.length > LARGO_DE_NOTA) {
      this.errorNota.set(MENSAJE_NOTA_LARGA);
      bien = false;
    }
    if (!bien) return null;
    const cuerpo: {
      codigo?: string;
      nombre?: string;
      categoriaId?: string;
      precio?: { listaPrecioId?: string; importe: number };
      nota?: string;
    } = {};
    if (codigo !== a.codigo) cuerpo.codigo = codigo;
    if (nombre !== a.nombre) cuerpo.nombre = nombre;
    if (this.categoriaId() && this.categoriaId() !== a.categoriaId)
      cuerpo.categoriaId = this.categoriaId();
    if (importe) {
      const valor = Number(importe);
      const lista = this.listaId();
      if (valor !== a.precio?.importe || (lista && lista !== a.precio?.listaPrecioId)) {
        cuerpo.precio = lista ? { listaPrecioId: lista, importe: valor } : { importe: valor };
      }
    }
    if (nota) cuerpo.nota = nota;
    return cuerpo;
  }

  protected async adoptar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.enviando() || !this.porRevisar()) return;
    const cuerpo = this.cuerpoDeAdopcion();
    if (!cuerpo) {
      setTimeout(() => this.enfocar('[aria-invalid="true"]'));
      return;
    }
    await this.mandar(() => this.servicio.adoptar(this.alta().id, cuerpo), MENSAJE_ADOPTADA);
  }

  protected async unir(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.enviando() || !this.porRevisar()) return;
    if (!this.confirmando()) {
      this.limpiarErrores();
      const nota = this.nota().trim();
      if (!this.sustitutoId()) this.errorSustituto.set(MENSAJE_ELIGE_SUSTITUTO);
      if (!nota) this.errorNota.set(MENSAJE_NOTA_OBLIGATORIA);
      else if (nota.length > LARGO_DE_NOTA) this.errorNota.set(MENSAJE_NOTA_LARGA);
      if (this.errorSustituto() || this.errorNota()) {
        setTimeout(() => this.enfocar('[aria-invalid="true"]'));
        return;
      }
      this.confirmando.set(true);
      setTimeout(() => this.enfocar('[data-confirmar-union]'));
      return;
    }
    const codigo = this.codigo().trim();
    const cuerpo: CuerpoDeUnion = {
      sustitutoId: this.sustitutoId(),
      nota: this.nota().trim(),
      ...(codigo ? { codigo } : {}),
    };
    await this.mandar(() => this.servicio.unir(this.alta().id, cuerpo), MENSAJE_UNIDA);
  }

  private async mandar(
    enviar: () => Promise<{ ok: true } | { ok: false; error: { estado: number; mensaje: string } }>,
    exito: string,
  ): Promise<void> {
    this.enviando.set(true);
    this.aviso.set(null);
    const r = await enviar();
    this.enviando.set(false);
    if (r.ok) {
      this.modo.set(null);
      this.confirmando.set(false);
      this.aviso.set({ tono: 'correcto', texto: exito });
      this.resuelta.emit();
      this.releer.emit();
      setTimeout(() => this.enfocarFueraDelFormulario());
      return;
    }
    const e = r.error;
    const sinRespuesta = e.estado <= 0 || e.estado >= 500;
    this.confirmando.set(false);
    this.aviso.set({
      tono: 'peligro',
      texto: sinRespuesta ? `${e.mensaje} ${MENSAJE_SIN_CONFIRMAR}` : e.mensaje,
    });
    // 409 y 422: el servidor puede haber cambiado el estado; se relee sin tocar lo capturado.
    if (e.estado === 409 || e.estado === 422) this.releer.emit();
    setTimeout(() => this.enfocar('form input, form select'));
  }

  private enfocar(selector: string): void {
    this.anfitrion.nativeElement.querySelector<HTMLElement>(selector)?.focus();
  }

  /** Tras resolver desaparece el formulario: el foco vuelve al título del panel. */
  private enfocarFueraDelFormulario(): void {
    this.anfitrion.nativeElement
      .closest('[data-panel]')
      ?.querySelector<HTMLElement>('[data-titulo-panel]')
      ?.focus();
  }
}
