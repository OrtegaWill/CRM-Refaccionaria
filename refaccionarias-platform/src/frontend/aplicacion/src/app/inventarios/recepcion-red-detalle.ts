import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { esMayor, esMenor, restar, sumar } from '@nucleo/comun/decimal';
import { EnvioCongelado, EnvioResuelto } from '@nucleo/comun/envio-congelado';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { InventariosServicio } from '@nucleo/inventarios';
import type { ErrorDeApi, LineaDeTraspasoEntrante, TraspasoEntrante } from '@nucleo/inventarios';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  Insignia,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { operacionEnDialogo } from '@ui/superposicion/operacion-en-dialogo';
import { confirmar } from '../administracion/compartido/confirmacion';
import { mostrarFecha } from '../ter-cat/comun';
import { AlmacenesDeInv } from './almacenes.servicio';
import { aCantidad, cantidad, conMensajeDeConflicto, errorDeCantidad } from './comun-inv';
import { PERMISOS_INV } from './permisos';
import { ETIQUETA_DE_ENTRANTE, TONO_DE_ENTRANTE } from './recepcion-red-etiquetas';
import { SelectorAlmacen } from './selector-almacen';
import { SucursalesDeRed } from './solicitud-red-sucursales';

type ResultadoDeRecepcion = Awaited<ReturnType<InventariosServicio['recibirTraspasoEntrante']>>;

interface EntradaDeLinea {
  readonly buena: string;
  readonly danada: string;
}

/** Una cantidad escrita: vacío es cero; coma, negativo o texto son error. */
function leerEntrada(texto: string): { n: number; error: string | null } {
  const t = texto.trim();
  if (!t) return { n: 0, error: null };
  const n = aCantidad(t);
  if (n === null || esMenor(n, 0))
    return { n: 0, error: errorDeCantidad(t, 'Escriba una cantidad válida (cero o más).') };
  return { n, error: null };
}

/**
 * Recepción de un traspaso enviado por otra sucursal (SPEC-INV-003 §5.1 y §6.5, AC-INV-12, US-INV-020; IT-465). Cada
 * cantidad es **de esta entrega** (la recepción puede ser total, parcial en varias entregas o con daño); lo dañado no
 * entra al inventario. Lo recibido más lo dañado no puede pasar de lo que falta por llegar. Si el traspaso no trae
 * almacén de destino, el primero se elige aquí. Pide `inv.traspaso.recibir`. El costo de envío solo se ve con
 * `cat.costo.consultar`; nunca se manda ni se escribe. Un envío sin respuesta queda congelado y se repite igual, con
 * la misma clave (L27).
 */
@Component({
  selector: 'app-recepcion-red-detalle',
  imports: [Aviso, Boton, Campo, Insignia, SelectorAlmacen],
  template: `
    <div class="formulario">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      @if (entrante(); as t) {
        <p class="insignias">
          <ui-insignia [tono]="tono(t.estado)" [texto]="etiqueta(t.estado)" />
        </p>
        <dl class="datos" data-datos>
          <dt>Folio de la sucursal que envió</dt>
          <dd>{{ t.folio }}</dd>
          <dt>Sucursal de origen</dt>
          <dd>{{ sucursales.nombre(t.sucursalOrigenId) }}</dd>
          @if (t.almacenDestinoId) {
            <dt>Almacén que recibe</dt>
            <dd>{{ almacenes.nombre(t.almacenDestinoId) }}</dd>
          }
          @if (t.motivo) {
            <dt>Motivo</dt>
            <dd>{{ t.motivo }}</dd>
          }
          <dt>Enviado el</dt>
          <dd>{{ fecha(t.enviadoEn) }}</dd>
        </dl>
        @if (porConfirmar()) {
          <ui-aviso tono="advertencia" data-por-confirmar>
            No sabemos si la recepción quedó registrada. Reintente: se vuelve a enviar exactamente
            lo mismo y no se duplica.
            <button
              uiBoton
              type="button"
              data-reintentar
              [disabled]="operacion.enVuelo()"
              (click)="reintentar()"
            >
              Reintentar
            </button>
          </ui-aviso>
        }
        @if (puedeCapturar()) {
          @if (!t.almacenDestinoId) {
            <app-selector-almacen
              etiqueta="Almacén que recibe"
              [error]="errorAlmacen()"
              [deshabilitado]="bloqueada()"
              [(valor)]="almacen"
            />
          }
        }
        <table class="tabla-simple" aria-label="Productos del traspaso" data-lineas>
          <thead>
            <tr>
              <th scope="col">Producto</th>
              <th scope="col" class="cifra">Enviado</th>
              <th scope="col" class="cifra">Recibido</th>
              <th scope="col" class="cifra">Dañado</th>
              <th scope="col" class="cifra">En tránsito</th>
              @if (verCosto()) {
                <th scope="col" class="cifra">Costo de envío</th>
              }
              @if (puedeCapturar()) {
                <th scope="col">Recibir ahora</th>
              }
            </tr>
          </thead>
          <tbody>
            @for (l of t.lineas; track l.id) {
              <tr data-linea>
                <td>{{ l.codigo }} · {{ l.nombre }}</td>
                <td class="cifra">{{ cant(l.cantidadEnviada) }}</td>
                <td class="cifra">{{ cant(l.cantidadRecibida) }}</td>
                <td class="cifra">{{ cant(l.cantidadDanada) }}</td>
                <td class="cifra">{{ cant(l.enTransito) }}</td>
                @if (verCosto()) {
                  <td class="cifra">
                    {{
                      l.costoEnvio === null || l.costoEnvio === undefined ? '' : cant(l.costoEnvio)
                    }}
                  </td>
                }
                @if (puedeCapturar()) {
                  <td>
                    <ui-campo
                      [etiqueta]="'En buen estado de ' + l.codigo"
                      [valor]="entrada(l.id).buena"
                      [error]="errores()[l.id + ':buena'] ?? null"
                      [deshabilitado]="bloqueada()"
                      (valorChange)="cambiar(l.id, 'buena', $event)"
                    />
                    <ui-campo
                      [etiqueta]="'Dañado de ' + l.codigo"
                      [valor]="entrada(l.id).danada"
                      [error]="errores()[l.id + ':danada'] ?? null"
                      [deshabilitado]="bloqueada()"
                      (valorChange)="cambiar(l.id, 'danada', $event)"
                    />
                  </td>
                }
              </tr>
            }
          </tbody>
        </table>
        @if (errorLineas()) {
          <p class="ayuda" role="alert" data-error-lineas>{{ errorLineas() }}</p>
        }
        <div class="acciones">
          <button
            uiBoton
            type="button"
            variante="fantasma"
            (click)="ref.intentarCerrar(huboCambio())"
          >
            Cerrar
          </button>
          @if (puedeCapturar()) {
            <button
              uiBoton
              type="button"
              variante="primario"
              data-recibir
              [disabled]="bloqueada()"
              (click)="recibir()"
            >
              Registrar recepción
            </button>
          }
        </div>
      } @else if (!error()) {
        <p class="texto" role="status">Cargando traspaso…</p>
      }
    </div>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RecepcionRedDetalle {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly almacenes = inject(AlmacenesDeInv);
  protected readonly sucursales = inject(SucursalesDeRed);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly datos = inject(DATOS_SUPERPOSICION) as { id: string };
  private readonly usuario = this.sesion.usuario();
  protected readonly congelado = new EnvioCongelado<string, ResultadoDeRecepcion>();
  protected readonly porConfirmar = this.congelado.porConfirmar;
  protected readonly operacion = operacionEnDialogo(this.ref, {
    confirmarCierre: () =>
      confirmar(this.superposicion, {
        titulo: 'Recepción sin confirmar',
        mensaje:
          'La recepción pudo quedar registrada. Si cierra, revise lo recibido en la lista antes de repetirla.',
        textoConfirmar: 'Cerrar sin confirmar',
      }),
    sinRespuesta: () => this.congelado.porConfirmar(),
  });

  protected readonly entrante = signal<TraspasoEntrante | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly huboCambio = signal(false);
  protected readonly almacen = signal<string | null>(null);
  protected readonly errorAlmacen = signal<string | null>(null);
  protected readonly errorLineas = signal<string | null>(null);
  protected readonly entradas = signal<Readonly<Record<string, EntradaDeLinea>>>({});
  protected readonly errores = signal<Readonly<Record<string, string>>>({});
  /** Identificador de esta recepción: el mismo en los reintentos; cambia solo tras registrarse. */
  private recepcionId = uuidV7();

  protected readonly bloqueada = computed(() => this.operacion.enVuelo() || this.porConfirmar());
  protected readonly puedeRecibir = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.recibirTraspaso),
  );
  protected readonly puedeCapturar = computed(() => {
    const t = this.entrante();
    return this.puedeRecibir() && !!t && (t.estado === 'enviado' || t.estado === 'recibidoParcial');
  });
  /** Sin `cat.costo.consultar` el costo no se muestra aunque llegara en la respuesta. */
  protected readonly verCosto = computed(
    () =>
      tienePermiso(this.sesion.permisos(), PERMISOS_INV.costo) &&
      (this.entrante()?.lineas.some((l) => l.costoEnvio !== undefined && l.costoEnvio !== null) ??
        false),
  );

  protected etiqueta = (e: TraspasoEntrante['estado']) => ETIQUETA_DE_ENTRANTE[e];
  protected tono = (e: TraspasoEntrante['estado']) => TONO_DE_ENTRANTE[e];
  protected fecha = mostrarFecha;
  protected cant = cantidad;
  protected entrada = (id: string): EntradaDeLinea =>
    this.entradas()[id] ?? { buena: '', danada: '' };

  constructor() {
    void this.almacenes.asegurar();
    void this.sucursales.asegurar();
    void this.cargar();
  }

  private async cargar(): Promise<void> {
    const r = await this.api.obtenerTraspasoEntrante(this.datos.id);
    if (r.ok) this.entrante.set(r.valor);
    else this.error.set(r.error);
  }

  protected cambiar(lineaId: string, campo: 'buena' | 'danada', texto: string): void {
    this.entradas.update((e) => ({
      ...e,
      [lineaId]: { ...this.entrada(lineaId), [campo]: texto },
    }));
  }

  /** Lo capturado, ya validado contra lo que falta por llegar; `null` si algo no es válido (y lo dice). */
  private validar(t: TraspasoEntrante): RecepcionLineas | null {
    const errores: Record<string, string> = {};
    const lineas: { lineaId: string; cantidadRecibida: number; cantidadDanada?: number }[] = [];
    let otro: string | null = null;
    for (const l of t.lineas) {
      const e = this.entrada(l.id);
      const b = leerEntrada(e.buena);
      const d = leerEntrada(e.danada);
      if (b.error) errores[`${l.id}:buena`] = b.error;
      if (d.error) errores[`${l.id}:danada`] = d.error;
      if (b.error || d.error) continue;
      if (esMayor(sumar(b.n, d.n), faltante(l))) {
        otro = `Lo recibido más lo dañado de ${l.codigo} no puede pasar de lo que falta por llegar (${cantidad(faltante(l))}).`;
        errores[`${l.id}:buena`] = 'Más de lo que falta por llegar.';
        continue;
      }
      if (b.n === 0 && d.n === 0) continue;
      lineas.push({
        lineaId: l.id,
        cantidadRecibida: b.n,
        ...(d.n > 0 ? { cantidadDanada: d.n } : {}),
      });
    }
    this.errores.set(errores);
    this.errorAlmacen.set(null);
    this.errorLineas.set(otro);
    if (Object.keys(errores).length > 0) return null;
    if (lineas.length === 0) {
      this.errorLineas.set(
        'No hay nada que recibir: escriba lo recibido o lo dañado de alguna línea.',
      );
      return null;
    }
    if (!t.almacenDestinoId && !this.almacen()) {
      this.errorAlmacen.set('Elija el almacén que recibe.');
      return null;
    }
    return lineas;
  }

  protected async recibir(): Promise<void> {
    const t = this.entrante();
    if (!t || this.bloqueada()) return;
    this.error.set(null);
    const lineas = this.validar(t);
    if (!lineas) return;
    const almacenId = t.almacenDestinoId ? undefined : (this.almacen() ?? undefined);
    const cuerpo = {
      recepcionId: this.recepcionId,
      ...(almacenId ? { almacenId } : {}),
      lineas,
      version: t.version,
    };
    const r = await this.operacion.enviar(() =>
      this.congelado.enviar('Recepción registrada', (k) =>
        this.api.recibirTraspasoEntrante(t.id, cuerpo, k),
      ),
    );
    await this.alResolver(r);
  }

  protected async reintentar(): Promise<void> {
    if (this.operacion.enVuelo() || !this.porConfirmar()) return;
    this.error.set(null);
    await this.alResolver(await this.operacion.enviar(() => this.congelado.reintentar()));
  }

  private async alResolver(e: EnvioResuelto<string, ResultadoDeRecepcion> | null): Promise<void> {
    if (!e || e.destino === 'por-confirmar') return;
    if (this.operacion.soltada()) {
      this.avisarTarde();
      return;
    }
    if (this.ref.cerrada) return;
    const r = e.resultado;
    if (!r.ok) {
      const c = r.error.codigo;
      // Otra persona lo cambió o ya se registró: se relee y nada se reenvía solo.
      if (c === 'core.version_obsoleta' || c === 'inv.recepcion.ya_registrada') {
        await this.cargar();
        if (c === 'inv.recepcion.ya_registrada') this.huboCambio.set(true);
      }
      this.error.set(
        conMensajeDeConflicto(
          r.error,
          'Otra persona cambió este traspaso mientras usted trabajaba. Ya se volvió a leer: revise lo que falta por llegar y confirme de nuevo.',
        ),
      );
      return;
    }
    this.notificaciones.mostrar(e.datos);
    this.entrante.set(r.valor);
    this.huboCambio.set(true);
    this.entradas.set({});
    this.errores.set({});
    this.recepcionId = uuidV7();
  }

  /** Se cerró en vuelo: solo se avisa, y nunca a quien ya no es la misma sesión (IT-029). */
  private avisarTarde(): void {
    const estado = this.sesion.estado();
    if (estado === 'sin-sesion' || estado === 'terminal-no-autorizada') return;
    if (this.sesion.usuario() !== this.usuario) return;
    this.notificaciones.mostrar(
      'La recepción que usted cerró pudo quedar registrada: revise la lista.',
    );
  }
}

type RecepcionLineas = { lineaId: string; cantidadRecibida: number; cantidadDanada?: number }[];

/** Lo que aún no llega: enviado menos recibido menos dañado. */
function faltante(l: LineaDeTraspasoEntrante): number {
  return restar(restar(l.cantidadEnviada, l.cantidadRecibida), l.cantidadDanada);
}
