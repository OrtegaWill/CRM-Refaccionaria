import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { Aviso } from '@ui/aviso/aviso';
import { Boton } from '@ui/boton/boton';
import { Campo } from '@ui/campo/campo';
import { EstadoVacio } from '@ui/estado-vacio/estado-vacio';
import { Esqueleto } from '@ui/esqueleto/esqueleto';
import { Insignia } from '@ui/insignia/insignia';
import { OrganizacionServicio } from '../organizacion.servicio';
import type { DatosDeEmpresa, Empresa } from '../organizacion.tipos';
import {
  CODIGO_PERMISO_DENEGADO,
  CODIGO_VERSION_OBSOLETA,
  MENSAJE_SIN_PERMISO_LISTA,
  MENSAJE_SOLO_LECTURA_EMPRESAS,
} from '../portal.mensajes';
import { ESTILOS_PORTAL } from './estilos';
import { enfocarPrimerError } from './foco';

/** Al terminar una petición, enfoca el primer campo del formulario abierto. */
export function enfocarFormulario(anfitrion: ElementRef<HTMLElement>): void {
  setTimeout(() => anfitrion.nativeElement.querySelector<HTMLElement>('form input')?.focus());
}

/**
 * Empresas de la organización (SPEC-SYN-003 §6 y §7.1): listar, crear y editar con `core.sucursal.administrar`. Editar manda
 * la empresa completa y la versión leída; un 409 relee la lista y conserva lo escrito. Un 403 nunca se muestra como lista
 * vacía (D1: sin ruta de permisos, las acciones se ofrecen y el servidor decide). IT-727c: la empresa adoptada sin línea
 * base aceptada (`lineaBasePendiente`) es de solo lectura.
 */
@Component({
  selector: 'app-portal-empresas',
  imports: [Aviso, Boton, Campo, EstadoVacio, Esqueleto, Insignia],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [ESTILOS_PORTAL, '.casilla { display: flex; gap: var(--space-2); align-items: center; }'],
  template: `
    <section class="tarjeta" aria-labelledby="portal-empresas">
      <h1 id="portal-empresas">Empresas</h1>
      @if (haySoloLectura()) {
        <ui-aviso tono="advertencia" data-solo-lectura>{{ textoSoloLectura }}</ui-aviso>
      }
      <div class="acciones">
        <button uiBoton type="button" variante="primario" (click)="abrir(null, $event)">
          Nueva empresa
        </button>
      </div>
      @if (editando() !== null) {
        <form
          novalidate
          class="tarjeta"
          aria-labelledby="portal-empresa-form"
          (submit)="guardar($event)"
          (keydown.escape)="cancelar()"
        >
          <h2 id="portal-empresa-form">
            {{ editando() === 'nueva' ? 'Nueva empresa' : 'Editar empresa' }}
          </h2>
          @if (errorForm(); as texto) {
            <ui-aviso tono="peligro" data-error-form>{{ texto }}</ui-aviso>
          }
          <ui-campo etiqueta="Razón social" [(valor)]="razonSocial" [error]="err('razonSocial')" />
          <ui-campo
            etiqueta="Identificador fiscal"
            [(valor)]="identificadorFiscal"
            [error]="err('identificadorFiscal')"
          />
          <ui-campo etiqueta="Moneda" [(valor)]="moneda" [error]="err('moneda')" />
          <ui-campo
            etiqueta="Zona horaria"
            marcador="Región/Ciudad"
            [(valor)]="zonaHoraria"
            [error]="err('zonaHoraria')"
          />
          <label class="casilla">
            <input
              type="checkbox"
              [checked]="preciosConImpuesto()"
              (change)="preciosConImpuesto.set($any($event.target).checked)"
            />
            Precios con impuesto
          </label>
          <div class="acciones">
            <button uiBoton type="submit" variante="primario" [disabled]="guardando()">
              {{ guardando() ? 'Guardando…' : 'Guardar' }}
            </button>
            <button uiBoton type="button" variante="fantasma" (click)="cancelar()">Cancelar</button>
          </div>
        </form>
      }
      @if (cargando()) {
        <ui-esqueleto texto="Cargando empresas" />
      } @else if (error(); as texto) {
        <ui-estado-vacio
          variante="error"
          titulo="No se pudieron cargar las empresas"
          [descripcion]="texto"
        >
          <button uiBoton accion type="button" (click)="cargar()">Reintentar</button>
        </ui-estado-vacio>
      } @else if (empresas().length === 0) {
        <ui-estado-vacio titulo="No hay empresas a su alcance">
          <button uiBoton accion type="button" (click)="cargar()">Actualizar</button>
        </ui-estado-vacio>
      } @else {
        <ul class="lista" aria-label="Empresas">
          @for (e of empresas(); track e.id) {
            <li class="fila" data-empresa>
              <div>
                <p>{{ e.razonSocial }}</p>
                <p>{{ e.identificadorFiscal }} · {{ e.moneda }} · {{ e.zonaHoraria }}</p>
                @if (e.lineaBasePendiente) {
                  <p>Precios con impuesto: {{ e.preciosConImpuesto ? 'Sí' : 'No' }}</p>
                }
              </div>
              @if (!e.activo) {
                <ui-insignia tono="neutra" texto="Inactiva" />
              }
              @if (e.lineaBasePendiente) {
                <ui-insignia tono="neutra" texto="Solo lectura" />
              } @else {
                <button
                  uiBoton
                  type="button"
                  [attr.aria-label]="'Editar ' + e.razonSocial"
                  (click)="abrir(e, $event)"
                >
                  Editar
                </button>
              }
            </li>
          }
        </ul>
      }
    </section>
  `,
})
export class EmpresasDelPortal {
  private readonly org = inject(OrganizacionServicio);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly empresas = signal<readonly Empresa[]>([]);
  protected readonly cargando = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly textoSoloLectura = MENSAJE_SOLO_LECTURA_EMPRESAS;
  protected readonly haySoloLectura = computed(() =>
    this.empresas().some((e) => e.lineaBasePendiente),
  );

  /** `null`: sin formulario; `'nueva'`: alta; si no, el id de la empresa que se edita. */
  protected readonly editando = signal<string | null>(null);
  private version = 0;
  protected readonly razonSocial = signal('');
  protected readonly identificadorFiscal = signal('');
  protected readonly moneda = signal('');
  protected readonly zonaHoraria = signal('');
  protected readonly preciosConImpuesto = signal(false);
  protected readonly guardando = signal(false);
  protected readonly errorForm = signal<string | null>(null);
  protected readonly errores = signal<Readonly<Record<string, string>>>({});
  private focoPrevio: HTMLElement | null = null;

  constructor() {
    void this.cargar();
  }

  protected err(campo: string): string | null {
    return this.errores()[campo] ?? null;
  }

  protected async cargar(): Promise<void> {
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.org.empresas();
    this.cargando.set(false);
    if (r.ok) this.empresas.set(r.valor);
    else
      this.error.set(
        r.error.codigo === CODIGO_PERMISO_DENEGADO ? MENSAJE_SIN_PERMISO_LISTA : r.error.mensaje,
      );
  }

  protected abrir(e: Empresa | null, evento: Event): void {
    this.focoPrevio = evento.currentTarget instanceof HTMLElement ? evento.currentTarget : null;
    this.editando.set(e ? e.id : 'nueva');
    this.version = e?.version ?? 0;
    this.razonSocial.set(e?.razonSocial ?? '');
    this.identificadorFiscal.set(e?.identificadorFiscal ?? '');
    this.moneda.set(e?.moneda ?? '');
    this.zonaHoraria.set(e?.zonaHoraria ?? '');
    this.preciosConImpuesto.set(e?.preciosConImpuesto ?? false);
    this.errorForm.set(null);
    this.errores.set({});
    enfocarFormulario(this.anfitrion);
  }

  protected cancelar(): void {
    if (this.guardando()) return;
    this.editando.set(null);
    const previo = this.focoPrevio;
    this.focoPrevio = null;
    if (previo?.isConnected) setTimeout(() => previo.focus());
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    const id = this.editando();
    if (id === null || this.guardando()) return;
    const datos: DatosDeEmpresa = {
      razonSocial: this.razonSocial().trim(),
      identificadorFiscal: this.identificadorFiscal().trim(),
      moneda: this.moneda().trim(),
      zonaHoraria: this.zonaHoraria().trim(),
      preciosConImpuesto: this.preciosConImpuesto(),
    };
    const faltan: Record<string, string> = {};
    if (!datos.razonSocial) faltan['razonSocial'] = 'Escriba la razón social.';
    if (!datos.identificadorFiscal)
      faltan['identificadorFiscal'] = 'Escriba el identificador fiscal.';
    if (!datos.moneda) faltan['moneda'] = 'Escriba la moneda (código de tres letras).';
    if (!datos.zonaHoraria) faltan['zonaHoraria'] = 'Escriba la zona horaria (Región/Ciudad).';
    this.errores.set(faltan);
    this.errorForm.set(null);
    if (Object.keys(faltan).length) {
      enfocarPrimerError(this.anfitrion);
      return;
    }
    this.guardando.set(true);
    const r =
      id === 'nueva'
        ? await this.org.crearEmpresa(datos)
        : await this.org.editarEmpresa(id, this.version, datos);
    this.guardando.set(false);
    if (r.ok) {
      this.cancelar();
      await this.cargar();
      return;
    }
    // Lo escrito se conserva siempre; un 409 de versión relee y toma la versión nueva para el siguiente intento.
    this.errores.set(r.error.campos ?? {});
    this.errorForm.set(r.error.mensaje);
    enfocarPrimerError(this.anfitrion);
    if (r.error.codigo === CODIGO_VERSION_OBSOLETA) {
      await this.cargar();
      const nueva = this.empresas().find((e) => e.id === id);
      if (nueva) this.version = nueva.version;
    }
  }
}
