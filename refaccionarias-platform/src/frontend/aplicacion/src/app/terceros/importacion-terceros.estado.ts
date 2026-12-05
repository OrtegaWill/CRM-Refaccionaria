import {
  DestroyRef,
  Injectable,
  InjectionToken,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { DOCUMENT } from '@angular/common';
import { CapturaServicio, SesionServicio, claveNueva, tienePermiso } from '@nucleo';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import type { ErrorDeApi, ImportacionDeTerceros, ResultadoApi } from '@nucleo/terceros';
import { TercerosServicio } from '@nucleo/terceros';
import { NotificacionServicio } from '@ui';
import { guardarArchivo } from '../archivos/guardar-archivo';
import { PERMISOS_TER } from '../ter-cat/permisos';

/** Cuántos errores y advertencias trae cada página (el `POST` trae hasta 100). */
export const OBSERVACIONES_POR_PAGINA = 100;
export const CARGAS_POR_PAGINA = 20;

/** Cada cuánto se consulta el avance de una carga. */
export const INTERVALO_AVANCE_TER_MS = new InjectionToken<number>('INTERVALO_AVANCE_TER_MS', {
  factory: () => 2000,
});

type Resultado = ResultadoApi<ImportacionDeTerceros>;

/**
 * Estado de la importación de clientes y proveedores (IT-228; SPEC-TER-001 §14.10). Vive fuera de la vista: al ir a otra
 * subsección y volver se conservan el archivo, la simulación con su `huella` y, sobre todo, el envío congelado con su
 * clave y su `id` (L27). Se borra cuando la sesión termina o entra otra persona.
 */
@Injectable({ providedIn: 'root' })
export class ImportacionDeTercerosEstado {
  private readonly api = inject(TercerosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly documento = inject(DOCUMENT);
  private readonly captura = inject(CapturaServicio);
  private readonly intervalo = inject(INTERVALO_AVANCE_TER_MS);
  private readonly envio = new EnvioCongelado<{ simular: boolean; id?: string }, Resultado>();

  readonly porConfirmar = this.envio.porConfirmar;

  readonly puedeVer = computed(() => this.tiene(PERMISOS_TER.importar));
  readonly puedeEnviar = computed(
    () => this.puedeVer() && this.tiene(PERMISOS_TER.crear) && this.tiene(PERMISOS_TER.editar),
  );
  readonly puedeCondiciones = computed(() => this.tiene(PERMISOS_TER.condiciones));

  readonly archivo = signal<File | null>(null);
  readonly rechazo = signal<string | null>(null);
  readonly ocupado = signal(false);
  /** Hay un envío en camino (`ocupado` solo bloquea los controles mientras dura). */
  private readonly enviando = signal(false);
  readonly error = signal<ErrorDeApi | null>(null);
  readonly resultado = signal<ImportacionDeTerceros | null>(null);
  readonly aplicando = signal<{
    id: string;
    filas: number;
    avance: number | null;
  } | null>(null);
  readonly paginaDeObservaciones = signal(1);
  readonly leyendo = signal(false);
  readonly cargas = signal<readonly ImportacionDeTerceros[] | null>(null);
  readonly errorDeCargas = signal<ErrorDeApi | null>(null);
  readonly paginaDeCargas = signal(1);
  readonly totalDeCargas = signal(0);

  /** La huella que dio el servidor al simular el archivo elegido sin errores; sin ella no se aplica. */
  private readonly huella = signal<string | null>(null);
  readonly puedeAplicar = computed(
    () => this.puedeEnviar() && this.archivo() !== null && this.huella() !== null,
  );

  readonly listas = computed(() => {
    const r = this.resultado();
    return [
      { clave: 'errores', titulo: 'Errores por fila', filas: r?.errores ?? [] },
      { clave: 'advertencias', titulo: 'Advertencias por fila', filas: r?.advertencias ?? [] },
    ].filter((l) => l.filas.length > 0);
  });
  readonly hayMasObservaciones = computed(() => {
    const r = this.resultado();
    if (!r) return false;
    const errores = r.errores?.length ?? 0;
    const hayErrores =
      r.totalErrores === undefined
        ? errores === OBSERVACIONES_POR_PAGINA
        : this.paginaDeObservaciones() * OBSERVACIONES_POR_PAGINA < r.totalErrores && errores > 0;
    return hayErrores || (r.advertencias?.length ?? 0) === OBSERVACIONES_POR_PAGINA;
  });

  /** Cambia al elegir otro archivo o ver otra carga: una respuesta anterior ya no se aplica. */
  private generacion = 0;
  /** Cambia al terminar la sesión: nada de lo que siga en camino es ya de quien está. */
  private sesionDeDatos = 0;
  private duenio: string | null = null;
  private vigilancia: ReturnType<typeof setTimeout> | null = null;
  private sondeo: ReturnType<typeof setTimeout> | null = null;
  /** Solo se consulta el avance con la vista a la vista; al volver se reanuda. */
  private enVista = false;

  constructor() {
    const hayEnvio = () => this.enviando() || this.porConfirmar();
    const quitar = this.captura.registrar(hayEnvio);
    const ventana = this.documento.defaultView;
    const alDescargar = (e: BeforeUnloadEvent) => {
      if (!hayEnvio()) return;
      e.preventDefault();
      e.returnValue = '';
    };
    ventana?.addEventListener('beforeunload', alDescargar);
    inject(DestroyRef).onDestroy(() => {
      quitar();
      ventana?.removeEventListener('beforeunload', alDescargar);
      this.salir();
    });
    // Lo de una persona (el archivo trae datos personales) no pasa a la siguiente.
    effect(() => {
      const estado = this.sesion.estado();
      const usuario = this.sesion.usuario();
      untracked(() => {
        const salio = estado === 'sin-sesion' || estado === 'terminal-no-autorizada';
        const otra = this.duenio !== null && usuario !== null && usuario !== this.duenio;
        if (salio || otra) this.limpiar();
        this.duenio = salio ? null : (usuario ?? this.duenio);
      });
    });
  }

  /** La vista aparece: se reanudan las consultas de avance que quedaron pendientes. */
  entrar(): void {
    this.enVista = true;
    const a = this.aplicando();
    if (a) this.sondear(a.id);
    const r = this.resultado();
    if (r?.estado === 'procesando') this.vigilar(r.id);
  }

  /** La vista desaparece: el estado (archivo, huella, envío congelado) se queda; las consultas paran. */
  salir(): void {
    this.enVista = false;
    this.detenerVigilancia();
    this.detenerSondeo();
  }

  private limpiar(): void {
    this.sesionDeDatos++;
    this.envio.descartar();
    this.detenerSondeo();
    this.archivo.set(null);
    this.rechazo.set(null);
    this.limpiarResultado();
    this.ocupado.set(false);
    this.enviando.set(false);
    this.aplicando.set(null);
    this.cargas.set(null);
    this.errorDeCargas.set(null);
    this.paginaDeCargas.set(1);
    this.totalDeCargas.set(0);
  }

  private tiene(permiso: string): boolean {
    return tienePermiso(this.sesion.permisos(), permiso);
  }

  async descargarPlantilla(): Promise<void> {
    this.error.set(null);
    const r = await this.api.descargarPlantillaDeImportacion();
    if (r.ok) guardarArchivo(r.valor, 'plantilla-terceros.csv', this.documento);
    else this.error.set(r.error);
  }

  elegir(archivos: FileList | null): void {
    if (this.ocupado() || this.porConfirmar()) return;
    const elegido = archivos?.[0] ?? null;
    const rechazado = elegido !== null && !/\.csv$/i.test(elegido.name);
    this.rechazo.set(
      rechazado
        ? 'Solo se acepta un archivo .csv. En Excel: Archivo, Guardar como, «CSV UTF-8 (delimitado por comas)».'
        : null,
    );
    this.archivo.set(rechazado ? null : elegido);
    this.limpiarResultado();
  }

  private limpiarResultado(): void {
    this.generacion++;
    this.detenerVigilancia();
    this.huella.set(null);
    this.resultado.set(null);
    this.error.set(null);
    this.paginaDeObservaciones.set(1);
    this.leyendo.set(false);
  }

  async enviar(simular: boolean): Promise<void> {
    const archivo = this.archivo();
    if (!archivo || !this.puedeEnviar() || this.ocupado() || this.porConfirmar()) return;
    // La simulación previa es obligatoria: sin su huella no se aplica nada.
    const huella = simular ? undefined : (this.huella() ?? undefined);
    if (!simular && !huella) return;
    const id = simular ? undefined : claveNueva();
    const filas = this.resultado()?.totalFilas ?? 0;
    this.error.set(null);
    this.detenerVigilancia();
    // Una lectura de otra carga o página que siga en camino ya no pisa el resultado de este envío.
    this.generacion++;
    this.leyendo.set(false);
    this.ocupado.set(true);
    this.enviando.set(true);
    const sesion = this.sesionDeDatos;
    if (id) {
      this.aplicando.set({ id, filas, avance: null });
      this.sondear(id);
    }
    const e = await this.envio.enviar({ simular, id }, (clave) =>
      this.api.importarTerceros({ archivo, simular, huella, id }, clave),
    );
    if (e && sesion === this.sesionDeDatos) await this.resolver(e.destino, e.resultado, e.datos);
  }

  async reintentar(): Promise<void> {
    if (this.ocupado()) return;
    this.error.set(null);
    this.ocupado.set(true);
    this.enviando.set(true);
    const sesion = this.sesionDeDatos;
    const e = await this.envio.reintentar();
    if (sesion !== this.sesionDeDatos) return;
    if (e) await this.resolver(e.destino, e.resultado, e.datos);
    else {
      this.ocupado.set(false);
      this.enviando.set(false);
    }
  }

  private async resolver(
    destino: 'aplicado' | 'no-aplicado' | 'por-confirmar',
    r: Resultado,
    datos: { simular: boolean },
  ): Promise<void> {
    this.detenerSondeo();
    this.aplicando.set(null);
    this.ocupado.set(false);
    this.enviando.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      if (destino !== 'no-aplicado') return;
      // Sin simulación vigente o con errores al aplicar: hay que simular otra vez.
      if (
        /^ter\.importacion\.(simulacion_requerida|simulacion_obsoleta|con_errores)$/.test(
          r.error.codigo ?? '',
        )
      )
        this.huella.set(null);
      const fallida = r.error.cuerpo?.['importacionId'];
      if (r.error.codigo === 'ter.importacion.con_errores' && typeof fallida === 'string') {
        this.resultado.set(null);
        void this.cargarAnteriores();
        await this.leerCarga(fallida, 1);
      }
      return;
    }
    this.paginaDeObservaciones.set(1);
    this.resultado.set(r.valor);
    const limpia = datos.simular && r.valor.estado === 'simulada' && r.valor.filasConError === 0;
    this.huella.set(limpia ? (r.valor.huella ?? null) : null);
    if (r.valor.estado === 'procesando') this.vigilar(r.valor.id);
    else if (!datos.simular && r.valor.estado === 'aplicada')
      this.notificaciones.mostrar('Importación aplicada');
    void this.cargarAnteriores();
  }

  /** Mientras la petición de aplicar sigue abierta, pregunta el avance con el `id` que eligió la terminal. */
  private sondear(id: string): void {
    this.detenerSondeo();
    if (!this.enVista) return;
    const temporizador = setTimeout(async () => {
      const r = await this.api.obtenerImportacion(id, { pagina: 1, tamano: 1 });
      // Detenido o reemplazado mientras se consultaba. Un 404 solo dice que aún no está registrada.
      if (this.sondeo !== temporizador) return;
      if (r.ok) this.aplicando.update((a) => (a ? { ...a, avance: r.valor.avance } : a));
      this.sondear(id);
    }, this.intervalo);
    this.sondeo = temporizador;
  }

  private detenerSondeo(): void {
    if (this.sondeo !== null) clearTimeout(this.sondeo);
    this.sondeo = null;
  }

  /** Una carga en segundo plano (202): se consulta hasta que termine. */
  private vigilar(id: string): void {
    this.detenerVigilancia();
    if (!this.enVista) return;
    const generacion = this.generacion;
    const temporizador = setTimeout(async () => {
      const pagina = this.paginaDeObservaciones();
      const r = await this.api.obtenerImportacion(id, {
        pagina,
        tamano: OBSERVACIONES_POR_PAGINA,
      });
      // Detenida, reemplazada o fuera de la vista mientras se consultaba.
      if (generacion !== this.generacion || this.vigilancia !== temporizador) return;
      if (!r.ok) {
        this.error.set(r.error);
        if (r.error.clase === 'sin-red' || r.error.clase === 'servidor') this.vigilar(id);
        return;
      }
      this.error.set(null);
      this.resultado.set(r.valor);
      if (r.valor.estado === 'procesando') this.vigilar(id);
      else {
        if (r.valor.estado === 'aplicada') this.notificaciones.mostrar('Importación aplicada');
        void this.cargarAnteriores();
      }
    }, this.intervalo);
    this.vigilancia = temporizador;
  }

  private detenerVigilancia(): void {
    if (this.vigilancia !== null) clearTimeout(this.vigilancia);
    this.vigilancia = null;
  }

  private async leerCarga(id: string, pagina: number): Promise<void> {
    const generacion = this.generacion;
    this.leyendo.set(true);
    const r = await this.api.obtenerImportacion(id, { pagina, tamano: OBSERVACIONES_POR_PAGINA });
    if (generacion !== this.generacion) return;
    this.leyendo.set(false);
    if (!r.ok) {
      // El error de la carga que se intentaba aplicar no se tapa con el de esta lectura.
      if (!this.error()) this.error.set(r.error);
      return;
    }
    this.paginaDeObservaciones.set(pagina);
    this.resultado.set(r.valor);
    if (r.valor.estado === 'procesando') this.vigilar(id);
  }

  verObservaciones(pagina: number): void {
    const r = this.resultado();
    if (!r || pagina < 1) return;
    this.error.set(null);
    this.detenerVigilancia();
    this.generacion++;
    void this.leerCarga(r.id, pagina);
  }

  /** Consultar una carga de la lista deja el archivo elegido sin simulación vigente en pantalla. */
  verCarga(id: string): void {
    if (this.ocupado() || this.porConfirmar()) return;
    this.limpiarResultado();
    void this.leerCarga(id, 1);
  }

  async cargarAnteriores(): Promise<void> {
    this.errorDeCargas.set(null);
    const pagina = this.paginaDeCargas();
    const sesion = this.sesionDeDatos;
    const r = await this.api.listarImportaciones({ pagina, tamano: CARGAS_POR_PAGINA });
    if (pagina !== this.paginaDeCargas() || sesion !== this.sesionDeDatos) return;
    if (!r.ok) {
      this.errorDeCargas.set(r.error);
      return;
    }
    this.cargas.set(r.valor.datos);
    this.totalDeCargas.set(r.valor.total);
  }

  irACargas(pagina: number): void {
    if (pagina < 1 || pagina === this.paginaDeCargas()) return;
    this.paginaDeCargas.set(pagina);
    void this.cargarAnteriores();
  }
}
