import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { esIgual, esMayor } from '@nucleo/comun/decimal';
import type {
  Clasificacion,
  DatosDePoliticaDePrecioSucursal,
  ErrorDeApi,
  ListaDePrecios,
  PoliticaDePrecioSucursal,
  ResultadoApi,
} from '@nucleo/catalogo';
import { CatalogoServicio } from '@nucleo/catalogo';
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
import { aFechaIso, mostrarFecha } from '../ter-cat/comun';

export interface DatosDeFormularioDePolitica {
  /** `null`: política nueva; con valor, se cambia esa. */
  readonly politica: PoliticaDePrecioSucursal | null;
  readonly listas: readonly ListaDePrecios[];
  readonly categorias: readonly Clasificacion[];
  readonly listaPrecioId: string | null;
}

/** Porcentaje con signo, punto decimal y cuatro decimales como máximo, dentro de ±999.9999 (la coma no se acepta). */
const PORCENTAJE = /^-?\d{1,3}(\.\d{1,4})?$/;
const aPorcentaje = (t: string): number | null =>
  PORCENTAJE.test(t.trim()) ? Number(t.trim()) : null;

/** 403 por alcance (D3): la web no conoce el alcance del permiso; el servidor exige el de empresa. */
export const MENSAJE_SOLO_ALCANCE_EMPRESA =
  'La política de precio de sucursal solo la administra quien tiene el permiso con alcance de toda la empresa.';

/** Traduce el 403 de permiso (no el de módulo de la PC) al mensaje de alcance. */
export function conMensajeDeAlcance(e: ErrorDeApi): ErrorDeApi {
  return e.clase === 'permiso' && e.codigo !== 'syn.dispositivo.modulo_no_admitido'
    ? { ...e, mensaje: MENSAJE_SOLO_ALCANCE_EMPRESA }
    : e;
}

/**
 * Alta o cambio de la política de precio de sucursal de una lista y, opcionalmente, de una categoría (IT-600;
 * SPEC-CAT-002 §5). Es dato de la empresa: `PUT` con `listaPrecioId`, `categoriaId` y, al cambiar, solo lo que cambió
 * más `version`. Un 409 de versión relee la política y la muestra; no reenvía. En una sucursal con enlace el servidor
 * responde 409 `syn.dato.lo_administra_el_central` (D4) y solo se muestra el mensaje.
 */
import { CampoFecha } from '../administracion/compartido/campo-fecha';

@Component({
  selector: 'app-politica-sucursal-formulario',
  imports: [CampoFecha, Aviso, Boton, Campo, Selector],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (sinConfirmar()) {
        <ui-aviso tono="advertencia" data-sin-confirmar>
          No sabemos si la política quedó guardada. «Reintentar» repite el mismo envío.
        </ui-aviso>
      }
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      @if (actual(); as p) {
        <p class="texto" data-destino>{{ nombreDestino(p) }}</p>
      } @else {
        <ui-selector
          etiqueta="Lista de precios"
          marcador="Elija la lista"
          [opciones]="opcionesListas"
          [buscable]="true"
          [error]="errorLista()"
          [deshabilitado]="congelado()"
          [(valor)]="listaPrecioId"
        />
        <ui-selector
          etiqueta="Categoría (vacío: toda la lista)"
          marcador="Toda la lista"
          [opciones]="opcionesCategorias"
          [buscable]="true"
          [deshabilitado]="congelado()"
          [(valor)]="categoriaId"
        />
      }
      <ui-campo
        etiqueta="Variación mínima (%)"
        [(valor)]="minimo"
        [error]="errorMinimo()"
        [deshabilitado]="congelado()"
      />
      <ui-campo
        etiqueta="Variación máxima (%)"
        [(valor)]="maximo"
        [error]="errorMaximo()"
        [deshabilitado]="congelado()"
      />
      <app-campo-fecha
        etiqueta="Vigente desde (AAAA-MM-DD, vacío: desde ahora)"
        [(valor)]="vigenteDesde"
        [error]="errorFecha()"
        [deshabilitado]="congelado()"
      />
      <label class="casilla-fila">
        <input
          class="casilla"
          type="checkbox"
          data-activa
          [checked]="activa()"
          [disabled]="congelado()"
          (change)="activa.set($any($event.target).checked)"
        />
        Política activa
      </label>
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.intentarCerrar()">
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario" [disabled]="operacion.enVuelo()">
          {{ sinConfirmar() ? 'Reintentar' : actual() ? 'Guardar cambios' : 'Crear política' }}
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PoliticaSucursalFormulario {
  private readonly api = inject(CatalogoServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeFormularioDePolitica;
  private readonly envio = new EnvioCongelado<null, ResultadoApi<PoliticaDePrecioSucursal>>();

  protected readonly operacion = operacionEnDialogo(this.ref, {
    confirmarCierre: () =>
      confirmar(this.superposicion, {
        titulo: 'Cerrar sin confirmar',
        mensaje: 'La política pudo quedar guardada. Antes de repetirla, revise la lista.',
        textoConfirmar: 'Cerrar',
        destructiva: true,
      }),
    sinRespuesta: () => this.envio.porConfirmar(),
  });

  protected readonly opcionesListas: OpcionSelector[] = this.datos.listas
    .filter((l) => l.activa)
    .map((l) => ({ valor: l.id, etiqueta: l.nombre }));
  protected readonly opcionesCategorias: OpcionSelector[] = this.datos.categorias
    .filter((c) => c.activo)
    .map((c) => ({ valor: c.id, etiqueta: c.nombre }));

  /** La política que se cambia, con su `version`; se reemplaza al releer tras un 409. */
  protected readonly actual = signal<PoliticaDePrecioSucursal | null>(this.datos.politica);
  private fechaMostrada = this.datos.politica ? mostrarFecha(this.datos.politica.vigenteDesde) : '';
  protected readonly listaPrecioId = signal<string | null>(this.datos.listaPrecioId);
  protected readonly categoriaId = signal<string | null>(null);
  protected readonly minimo = signal(
    this.datos.politica ? String(this.datos.politica.variacionMinPct) : '',
  );
  protected readonly maximo = signal(
    this.datos.politica ? String(this.datos.politica.variacionMaxPct) : '',
  );
  protected readonly vigenteDesde = signal(this.fechaMostrada);
  protected readonly activa = signal(this.datos.politica?.activa ?? true);
  protected readonly errorLista = signal<string | null>(null);
  protected readonly errorMinimo = signal<string | null>(null);
  protected readonly errorMaximo = signal<string | null>(null);
  protected readonly errorFecha = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly sinConfirmar = this.envio.porConfirmar;
  protected readonly congelado = () => this.operacion.enVuelo() || this.envio.porConfirmar();

  protected nombreDestino(p: PoliticaDePrecioSucursal): string {
    const lista = this.datos.listas.find((l) => l.id === p.listaPrecioId)?.nombre ?? 'Lista';
    if (!p.categoriaId) return `${lista} · toda la lista`;
    const cat = this.datos.categorias.find((c) => c.id === p.categoriaId)?.nombre ?? 'categoría';
    return `${lista} · ${cat}`;
  }

  /** Valida y arma el cuerpo; `null` si falta algo o no hay cambios. */
  private armar(): DatosDePoliticaDePrecioSucursal | null {
    const p = this.actual();
    this.errorLista.set(p || this.listaPrecioId() ? null : 'Elija la lista.');
    const min = aPorcentaje(this.minimo());
    const max = aPorcentaje(this.maximo());
    const formato =
      'Escriba un porcentaje con punto decimal y hasta cuatro decimales (puede ser negativo).';
    this.errorMinimo.set(min === null ? formato : null);
    this.errorMaximo.set(max === null ? formato : null);
    if (min !== null && max !== null) {
      if (esMayor(-100, min)) this.errorMinimo.set('La variación mínima no baja de -100 %.');
      else if (esMayor(min, max))
        this.errorMinimo.set('La variación mínima no puede pasar de la máxima.');
    }
    const textoFecha = this.vigenteDesde().trim();
    const fechaTocada = textoFecha !== this.fechaMostrada;
    const desde = !fechaTocada || textoFecha === '' ? undefined : (aFechaIso(textoFecha) ?? 'mal');
    this.errorFecha.set(desde === 'mal' ? 'Use AAAA-MM-DD o AAAA-MM-DD HH:mm.' : null);
    if (this.errorLista() || this.errorMinimo() || this.errorMaximo() || desde === 'mal')
      return null;
    if (!p) {
      return {
        listaPrecioId: this.listaPrecioId() as string,
        ...(this.categoriaId() ? { categoriaId: this.categoriaId() as string } : {}),
        variacionMinPct: min as number,
        variacionMaxPct: max as number,
        activa: this.activa(),
        ...(desde ? { vigenteDesde: desde } : {}),
      };
    }
    // Solo lo que cambió; un campo que no viene no cambia. `version` siempre.
    const cambios = {
      ...(!esIgual(min as number, p.variacionMinPct) ? { variacionMinPct: min as number } : {}),
      ...(!esIgual(max as number, p.variacionMaxPct) ? { variacionMaxPct: max as number } : {}),
      ...(this.activa() !== p.activa ? { activa: this.activa() } : {}),
      ...(desde ? { vigenteDesde: desde } : {}),
    };
    if (Object.keys(cambios).length === 0) {
      this.error.set({ clase: 'regla', mensaje: 'No hay cambios que guardar.', recargar: false });
      return null;
    }
    return {
      listaPrecioId: p.listaPrecioId,
      ...(p.categoriaId ? { categoriaId: p.categoriaId } : {}),
      ...cambios,
      version: p.version,
    };
  }

  /** Guardia de envío en curso: cubre también la consulta previa, antes de que `operacion` esté en vuelo. */
  private enCurso = false;

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.enCurso || this.operacion.enVuelo()) return;
    this.enCurso = true;
    try {
      await this.ejecutar();
    } finally {
      this.enCurso = false;
    }
  }

  private async ejecutar(): Promise<void> {
    let escritura;
    if (this.envio.porConfirmar()) {
      escritura = () => this.envio.reintentar();
    } else {
      this.error.set(null);
      const cuerpo = this.armar();
      if (!cuerpo) return;
      if (!this.actual()) {
        // Ya existe la de esa lista y categoría: se cambia desde la lista, con su versión.
        const previo = await this.api.listarPoliticasDeSucursal({
          pagina: 1,
          tamano: 200,
          listaPrecioId: cuerpo.listaPrecioId,
        });
        if (this.ref.cerrada) return;
        if (!previo.ok) {
          this.error.set(conMensajeDeAlcance(previo.error));
          return;
        }
        if (
          previo.valor.datos.some((x) => (x.categoriaId ?? null) === (cuerpo.categoriaId ?? null))
        ) {
          this.error.set({
            clase: 'regla',
            mensaje: 'Esa lista (y categoría) ya tiene política: cámbiela desde la lista.',
            recargar: false,
          });
          return;
        }
      }
      escritura = () => this.envio.enviar(null, (k) => this.api.fijarPoliticaDeSucursal(cuerpo, k));
    }
    const envio = await this.operacion.enviar(escritura);
    if (!envio) return;
    const r = envio.resultado;
    if (this.operacion.soltada()) {
      this.notificaciones.mostrar(
        r.ok
          ? 'La política de precio de sucursal quedó guardada.'
          : envio.destino === 'por-confirmar'
            ? 'No sabemos si la política quedó guardada: revise la lista antes de repetirla.'
            : `La política no se guardó. ${conMensajeDeAlcance(r.error).mensaje}`,
      );
      return;
    }
    if (this.ref.cerrada) return;
    if (r.ok) {
      this.notificaciones.mostrar('Política guardada');
      this.ref.cerrar(true);
      return;
    }
    if (envio.destino !== 'por-confirmar' && r.error.clase === 'version') {
      await this.releer();
      return;
    }
    this.error.set(conMensajeDeAlcance(r.error));
  }

  /** 409 de versión: se lee la política nueva y se muestra; lo tecleado se conserva y se vuelve a guardar a mano. */
  private async releer(): Promise<void> {
    const p = this.actual();
    if (!p) return;
    const r = await this.api.listarPoliticasDeSucursal({
      pagina: 1,
      tamano: 200,
      listaPrecioId: p.listaPrecioId,
    });
    if (this.ref.cerrada) return;
    const nueva = r.ok ? r.valor.datos.find((x) => x.id === p.id) : undefined;
    if (!nueva) {
      this.error.set({
        clase: 'version',
        mensaje:
          'Otra persona cambió esta política y no se pudo volver a leer. Cierre y abra la lista.',
        recargar: true,
      });
      return;
    }
    this.actual.set(nueva);
    const sinTocar = this.vigenteDesde().trim() === this.fechaMostrada;
    this.fechaMostrada = mostrarFecha(nueva.vigenteDesde);
    if (sinTocar) this.vigenteDesde.set(this.fechaMostrada);
    this.error.set({
      clase: 'version',
      mensaje: `Otra persona cambió esta política mientras usted la editaba: ahora va de ${nueva.variacionMinPct} % a ${nueva.variacionMaxPct} %, ${nueva.activa ? 'activa' : 'inactiva'}. Revise sus valores y guarde de nuevo.`,
      recargar: false,
    });
  }
}
