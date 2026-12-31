import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { SesionServicio, tienePermiso } from '@nucleo';
import { formatearImporte } from '@nucleo/comun/importe';
import { hoyEnZona } from '@nucleo/comun/hoy-en-zona';
import { ENTORNO } from '@nucleo/configuracion/entorno';
import { PosServicio } from '@nucleo/pos';
import { ReportesServicio } from '@nucleo/reportes';
import { moduloAdmitido } from '@nucleo/sesion/permisos';
import { CotizacionesServicio } from '@nucleo/ventas';
import { Tecla, FranjaIndicadores, TarjetaIndicador } from '@ui';
import { PaletaServicio } from '../paleta/paleta.servicio';
import { PERMISOS_REP } from '../reportes/permisos';
import { TableroServicio } from '../taller/tablero.servicio';

/** Un indicador de la franja de arriba: título, cifra, una línea de contexto y a dónde lleva. */
interface Indicador {
  readonly id: string;
  readonly titulo: string;
  readonly cifra: string;
  readonly nota: string;
  readonly ruta: string;
  readonly acento?: boolean;
}

/** Algo que pide atención hoy: qué pasa, qué conviene hacer y el botón que lleva ahí. */
interface Atencion {
  readonly id: string;
  readonly titulo: string;
  readonly texto: string;
  readonly boton: string;
  readonly ruta: string;
  readonly queryParams?: Record<string, string>;
}

interface Acceso {
  readonly titulo: string;
  readonly ruta: string;
  readonly modulo: string;
  readonly bandera?: 'venPos' | 'inv' | 'taller';
}

const ACCESOS: readonly Acceso[] = [
  { titulo: 'Nueva venta', ruta: '/venta', modulo: 'ven', bandera: 'venPos' },
  { titulo: 'Ventas del día', ruta: '/ventas/documentos', modulo: 'ven', bandera: 'venPos' },
  { titulo: 'Caja', ruta: '/caja/turno', modulo: 'pos', bandera: 'venPos' },
  { titulo: 'Existencias', ruta: '/existencias', modulo: 'inv', bandera: 'inv' },
  { titulo: 'Taller', ruta: '/taller', modulo: 'tal', bandera: 'taller' },
];

const numero = (v: unknown): number => {
  const n = typeof v === 'number' ? v : Number(v);
  return Number.isFinite(n) ? n : 0;
};
const plural = (n: number, uno: string, varios: string) => `${n} ${n === 1 ? uno : varios}`;

/** Buenos días, buenas tardes o buenas noches con la hora de la sucursal. */
function saludo(zona: string | undefined, ahora = new Date()): string {
  let hora = ahora.getHours();
  try {
    if (zona)
      hora = Number(
        new Intl.DateTimeFormat('en-US', {
          timeZone: zona,
          hour: 'numeric',
          hourCycle: 'h23',
        }).format(ahora),
      );
  } catch {
    // Zona desconocida: se usa la del equipo.
  }
  return hora < 12 ? 'Buenos días' : hora < 19 ? 'Buenas tardes' : 'Buenas noches';
}

/**
 * Inicio (diseño 2026-12, prototipo aprobado): indicadores del día, lo que pide atención y accesos rápidos. Solo lee lo que
 * el sistema ya da (reportes de REP, turno de POS, cotizaciones por vencer y tablero del taller); cada pieza se pide solo
 * con su bandera y su permiso, y lo que no se puede pedir no se pinta. Un fallo deja fuera esa pieza, sin aviso.
 */
@Component({
  selector: 'app-tablero-de-inicio',
  imports: [FranjaIndicadores, RouterLink, TarjetaIndicador, Tecla],
  templateUrl: './tablero-de-inicio.html',
  styleUrl: './tablero-de-inicio.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TableroDeInicio {
  private readonly sesion = inject(SesionServicio);
  private readonly banderas = inject(ENTORNO).banderas ?? {};
  private readonly reportes = inject(ReportesServicio);
  private readonly pos = inject(PosServicio);
  private readonly cotizaciones = inject(CotizacionesServicio);
  private readonly tablero = inject(TableroServicio);
  protected readonly paleta = inject(PaletaServicio);

  protected readonly saludo = signal(saludo(undefined));
  protected readonly lugar = signal('');
  protected readonly cargando = signal(true);
  /** IT-1357: detrás del cuadro «Cambie su contraseña» no se pide nada, así que no se dice «Revisando…». */
  protected readonly revisando = computed(
    () => this.cargando() && !this.sesion.debeCambiarContrasena(),
  );
  private readonly indicadoresSueltos = signal<Readonly<Record<string, Indicador>>>({});
  private readonly atencionSuelta = signal<Readonly<Record<string, Atencion>>>({});

  /** Siempre en el mismo orden, aunque las respuestas lleguen en otro. */
  protected readonly indicadores = computed(() => {
    const i = this.indicadoresSueltos();
    return ['vendido', 'cobrar', 'taller', 'agotarse'].map((k) => i[k]).filter((x) => !!x);
  });
  protected readonly atencion = computed(() => {
    const a = this.atencionSuelta();
    return ['turno', 'cotizaciones', 'agotarse', 'entregar', 'vencidos']
      .map((k) => a[k])
      .filter((x) => !!x);
  });
  protected readonly accesos = computed(() =>
    ACCESOS.filter(
      (a) =>
        (!a.bandera || this.banderas[a.bandera] === true) &&
        this.sesion.permisos().some((p) => p.permiso.startsWith(a.modulo + '.')) &&
        moduloAdmitido(this.sesion.modulosDeLaPc(), a.modulo),
    ),
  );

  private pedido = false;

  constructor() {
    // Con la contraseña temporal sin cambiar el servidor rechaza todo con 403 (primer acceso): se pide hasta cambiarla.
    effect(() => {
      if (this.sesion.permisosListos() && !this.sesion.debeCambiarContrasena() && !this.pedido)
        untracked(() => {
          this.pedido = true;
          void this.cargar();
        });
    });
  }

  private puede(p: string): boolean {
    return tienePermiso(this.sesion.permisos(), p);
  }

  private modulo(m: string): boolean {
    return moduloAdmitido(this.sesion.modulosDeLaPc(), m);
  }

  private indicador(i: Indicador): void {
    this.indicadoresSueltos.update((x) => ({ ...x, [i.id]: i }));
  }

  private atender(a: Atencion): void {
    this.atencionSuelta.update((x) => ({ ...x, [a.id]: a }));
  }

  private async cargar(): Promise<void> {
    const contexto = await this.sesion.contextoDeSesion();
    const zona = contexto?.sucursal.zonaHoraria;
    this.saludo.set(saludo(zona));
    this.lugar.set(contexto?.sucursal.nombre ?? '');
    const hoy = hoyEnZona(zona);
    await Promise.all([
      this.vendidoHoy(hoy),
      this.porCobrar(),
      this.taller(),
      this.porAgotarse(),
      this.turno(contexto?.sucursal.nombre ?? ''),
      this.cotizacionesPorVencer(),
    ]);
    this.cargando.set(false);
  }

  private get conReportes(): boolean {
    return this.banderas.rep === true && this.modulo('rep');
  }

  private async vendidoHoy(hoy: string | null): Promise<void> {
    const todas = this.puede(PERMISOS_REP.ventas);
    if (!hoy || !this.conReportes || (!todas && !this.puede(PERMISOS_REP.ventasPropias))) return;
    const r = await this.reportes.consultar({
      reporte: 'ventas',
      filtros: { desde: hoy, hasta: hoy },
      pagina: 1,
      tamano: 1,
    });
    if (!r.ok) return;
    const n = numero(r.valor.totales['documentos']);
    this.indicador({
      id: 'vendido',
      titulo: todas ? 'Vendido hoy' : 'Sus ventas de hoy',
      cifra: formatearImporte(numero(r.valor.totales['ventaNeta']), r.valor.moneda),
      nota: plural(n, 'venta', 'ventas'),
      ruta: '/ventas/documentos',
      acento: true,
    });
  }

  private async porCobrar(): Promise<void> {
    if (!this.conReportes || !this.puede(PERMISOS_REP.caja)) return;
    const [todo, vencidos] = await Promise.all([
      this.reportes.consultar({ reporte: 'cartera', filtros: {}, pagina: 1, tamano: 1 }),
      this.reportes.consultar({
        reporte: 'cartera',
        filtros: { soloVencidos: 'true' },
        pagina: 1,
        tamano: 1,
      }),
    ]);
    if (!todo.ok) return;
    const clientesVencidos = vencidos.ok ? numero(vencidos.valor.totales['clientes']) : 0;
    const vencido = numero(todo.valor.totales['vencido']);
    const ruta = this.banderas.fin === true ? '/credito/por-cobrar' : '/reportes/cartera';
    this.indicador({
      id: 'cobrar',
      titulo: 'Por cobrar',
      cifra: formatearImporte(numero(todo.valor.totales['saldo']), todo.valor.moneda),
      nota: vencidos.ok
        ? plural(clientesVencidos, 'cliente con saldo vencido', 'clientes con saldo vencido')
        : 'cartera de la sucursal',
      ruta,
    });
    if (vencidos.ok && clientesVencidos > 0)
      this.atender({
        id: 'vencidos',
        titulo: plural(clientesVencidos, 'cliente con saldo vencido', 'clientes con saldo vencido'),
        texto: `${formatearImporte(vencido, todo.valor.moneda)} en total.`,
        boton: 'Ver cobranza',
        ruta: '/reportes/cartera',
        queryParams: { soloVencidos: 'true' },
      });
  }

  private async taller(): Promise<void> {
    if (this.banderas.taller !== true || !this.conReportes || !this.modulo('tal')) return;
    if (!this.puede(PERMISOS_REP.taller)) return;
    const conTablero = this.puede('tal.orden.consultar_todas');
    const [ind, tarde] = await Promise.all([
      this.reportes.taller(),
      conTablero ? this.tablero.tablero({ soloRetrasadas: true }) : Promise.resolve(null),
    ]);
    if (!ind.ok) return;
    const abiertas = ind.valor.abiertas.reduce((s, a) => s + numero(a.total), 0);
    const listas = numero(ind.valor.abiertas.find((a) => a.estado === 'listaEntrega')?.total);
    const retrasadas =
      tarde && tarde.ok ? tarde.valor.columnas.reduce((s, c) => s + numero(c.total), 0) : null;
    const ruta = conTablero ? '/taller/tablero' : '/taller/ordenes';
    this.indicador({
      id: 'taller',
      titulo: 'Órdenes de taller',
      cifra: String(abiertas),
      nota:
        retrasadas !== null
          ? plural(retrasadas, 'retrasada', 'retrasadas')
          : plural(listas, 'lista para entregar', 'listas para entregar'),
      ruta,
    });
    if (listas > 0)
      this.atender({
        id: 'entregar',
        titulo: plural(listas, 'unidad lista para entregar', 'unidades listas para entregar'),
        texto: 'Avise al cliente para que pase por ella.',
        boton: 'Ver taller',
        ruta,
      });
  }

  private async porAgotarse(): Promise<void> {
    if (!this.conReportes || !this.puede(PERMISOS_REP.inventario)) return;
    const r = await this.reportes.consultar({
      reporte: 'por-agotarse',
      filtros: {},
      pagina: 1,
      tamano: 1,
    });
    if (!r.ok) return;
    const n = numero(r.valor.totales['productos'] ?? r.valor.total);
    this.indicador({
      id: 'agotarse',
      titulo: 'Productos por agotarse',
      cifra: String(n),
      nota: 'en su punto de reorden',
      ruta: '/reportes/por-agotarse',
    });
    if (n > 0) {
      const compras =
        this.banderas.com === true &&
        this.sesion.permisos().some((p) => p.permiso.startsWith('com.'));
      this.atender({
        id: 'agotarse',
        titulo: plural(n, 'producto por agotarse', 'productos por agotarse'),
        texto: compras ? 'Revise la sugerencia de compra.' : 'Revise el reporte para resurtir.',
        boton: compras ? 'Ver sugerencia' : 'Ver reporte',
        ruta: compras ? '/compras/sugerencia' : '/reportes/por-agotarse',
      });
    }
  }

  private async turno(sucursal: string): Promise<void> {
    if (this.banderas.venPos !== true || !this.modulo('pos')) return;
    if (!this.sesion.permisos().some((p) => p.permiso.startsWith('pos.'))) return;
    const r = await this.pos.turnoActual();
    if (!r.ok || !r.valor) return;
    const t = r.valor;
    this.lugar.set([t.caja.nombre, sucursal].filter(Boolean).join(' · '));
    if (t.deDiaAnterior)
      this.atender({
        id: 'turno',
        titulo: `Su turno de ${t.caja.nombre} es de otro día`,
        texto: 'Haga el corte para poder cobrar.',
        boton: 'Ir a Caja',
        ruta: '/caja/turno',
      });
  }

  private async cotizacionesPorVencer(): Promise<void> {
    if (this.banderas.venPos !== true || this.banderas.cotizaciones !== true) return;
    if (!this.modulo('ven') || !this.puede('ven.cotizacion.crear')) return;
    const r = await this.cotizaciones.listar({ pagina: 1, tamano: 1, porVencer: true });
    if (!r.ok || r.valor.total === 0) return;
    this.atender({
      id: 'cotizaciones',
      titulo: plural(
        r.valor.total,
        'cotización vence hoy o mañana',
        'cotizaciones vencen hoy o mañana',
      ),
      texto: 'Llame al cliente o conviértalas en venta.',
      boton: 'Ver cotizaciones',
      ruta: '/ventas/cotizaciones',
    });
  }
}
