import { Component, TemplateRef, signal, viewChild } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { violacionesAxe } from '../pruebas/axe';
import { textoDeEstilos } from '../pruebas/estilos';
import {
  ALTO_FILA_BASE,
  ALTO_FILA_MAX,
  ALTO_FILA_MIN,
  altoDeFilaValido,
  filasQueCaben,
} from './alto-fila';
import {
  ClaveFila,
  ColumnaTabla,
  ModoSeleccion,
  OrdenTabla,
  Tabla,
  VarianteVacioTabla,
  caracteresDeEncabezado,
} from './tabla';

interface Fila {
  id: number;
  codigo: string;
  descripcion: string;
  precio: number;
}

function filasDe(n: number): Fila[] {
  return Array.from({ length: n }, (_, i) => ({
    id: i + 1,
    codigo: `A-${String(i + 1).padStart(5, '0')}`,
    descripcion: `Artículo de prueba ${i + 1}`,
    precio: (i + 1) * 10.5,
  }));
}

@Component({
  imports: [Tabla],
  template: `
    <div style="height: 600px">
      <ui-tabla
        etiqueta="Artículos de prueba"
        [columnas]="columnas()"
        [filas]="filas()"
        [claveFila]="clave"
        [seleccionable]="modo()"
        [(seleccion)]="seleccion"
        [(orden)]="orden"
        [cargando]="cargando()"
        [conservarFilas]="conservar()"
        [altoFila]="altoFila()"
        [ajustar]="ajustar()"
        [varianteVacio]="variante()"
        tituloVacio="Sin artículos"
        [accionVacio]="accion()"
        (activar)="activados.push($event.id)"
        (accionVacioElegida)="accionesVacio = accionesVacio + 1"
      />
    </div>
    <ng-template #insignia let-fila
      ><b class="en-plantilla">{{ fila.codigo }}!</b></ng-template
    >
  `,
})
class Anfitrion {
  readonly insignia = viewChild.required<TemplateRef<{ $implicit: Fila }>>('insignia');
  readonly filas = signal<Fila[]>(filasDe(25));
  readonly modo = signal<ModoSeleccion>('ninguna');
  readonly cargando = signal(false);
  readonly conservar = signal(false);
  readonly altoFila = signal(36);
  readonly ajustar = signal(false);
  readonly variante = signal<VarianteVacioTabla>('sin-datos');
  readonly accion = signal('Agregar el primero');
  readonly columnas = signal<ColumnaTabla<Fila>[]>([
    { clave: 'codigo', encabezado: 'Código', tipo: 'codigo', ordenable: true },
    { clave: 'descripcion', encabezado: 'Descripción', peso: 3 },
    {
      clave: 'precio',
      encabezado: 'Precio',
      tipo: 'cifra',
      ordenable: true,
      valor: (f) => f.precio.toFixed(2),
    },
  ]);
  seleccion: ClaveFila[] = [];
  orden: OrdenTabla | null = null;
  activados: number[] = [];
  accionesVacio = 0;
  clave = (f: Fila) => f.id;
}

/** jsdom no mide ni implementa scrollIntoView: se imita para comprobar que la fila activa se lleva a la vista. */
function simularMedidas() {
  const ancho = Object.getOwnPropertyDescriptor(HTMLElement.prototype, 'offsetWidth');
  Object.defineProperty(HTMLElement.prototype, 'offsetWidth', { configurable: true, get: () => 1 });
  Element.prototype.scrollIntoView = function (this: Element) {
    visibles.push((this as HTMLElement).dataset['indice'] ?? '');
  };
  return () => {
    delete (Element.prototype as unknown as Record<string, unknown>)['scrollIntoView'];
    if (ancho) Object.defineProperty(HTMLElement.prototype, 'offsetWidth', ancho);
    else delete (HTMLElement.prototype as unknown as Record<string, unknown>)['offsetWidth'];
  };
}
const visibles: string[] = [];

describe('Tabla de datos (IT-006 T5, criterio 5; diseno-interfaz.md §4)', () => {
  let restaurar: () => void;
  let f: ComponentFixture<Anfitrion>;
  let a: Anfitrion;

  const el = () => f.nativeElement as HTMLElement;
  const rejilla = () => el().querySelector('[role="grid"]') as HTMLElement;
  const filasPintadas = () =>
    Array.from(el().querySelectorAll<HTMLElement>('.cuerpo [role="row"]'));
  const estable = async () => {
    f.detectChanges();
    await f.whenStable();
    await new Promise((r) => setTimeout(r, 25));
    f.detectChanges();
    await f.whenStable();
    f.detectChanges();
  };
  const tecla = async (key: string) => {
    rejilla().dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true }));
    await estable();
  };

  beforeEach(async () => {
    restaurar = simularMedidas();
    f = TestBed.createComponent(Anfitrion);
    a = f.componentInstance;
    await estable();
  });
  afterEach(() => restaurar());

  describe('columnas y encabezado', () => {
    it('cada columna marca su tipo: texto, código y cifra', async () => {
      const celdas = filasPintadas()[0].querySelectorAll<HTMLElement>('[role="gridcell"]');
      expect(Array.from(celdas).map((c) => c.dataset['tipo'])).toEqual([
        'codigo',
        'texto',
        'cifra',
      ]);
      expect(celdas[0].textContent).toContain('A-00001');
      expect(celdas[2].textContent).toContain('10.50');
      expect(await violacionesAxe(el())).toEqual([]);
    });

    it('código en monoespaciada, cifra a la derecha con cifras tabulares (tokens)', () => {
      const css = textoDeEstilos();
      expect(css).toMatch(/data-tipo=["']?codigo["']?[^{}]*\{[^}]*font:\s*var\(--text-code\)/);
      const cifra = css.match(/data-tipo=["']?cifra["']?\]?[^{}]*\{([^}]*)\}/)?.[1] ?? '';
      expect(cifra).toMatch(/text-align:\s*right/);
      expect(cifra).toMatch(/font-variant-numeric:\s*tabular-nums/);
    });

    it('el encabezado usa los roles de tabla y el nombre accesible', () => {
      expect(rejilla().getAttribute('aria-label')).toBe('Artículos de prueba');
      const encabezados = el().querySelectorAll('[role="columnheader"]');
      expect(Array.from(encabezados).map((e) => e.textContent?.trim())).toEqual([
        'Código',
        'Descripción',
        'Precio',
      ]);
    });

    it('DEC-255: la fila mide 36 px por omisión y se ajusta al rango de 32 a 62 px', async () => {
      expect(filasPintadas()[0].style.height).toBe('36px');
      a.altoFila.set(80);
      await estable();
      expect(filasPintadas()[0].style.height).toBe('62px');
      a.altoFila.set(10);
      await estable();
      expect(filasPintadas()[0].style.height).toBe('32px');
    });

    it('DEC-255: ALTO_FILA_BASE es 36 y el rango es de 32 a 62 (regla de 36 px)', () => {
      expect([ALTO_FILA_MIN, ALTO_FILA_BASE, ALTO_FILA_MAX]).toEqual([32, 36, 62]);
      expect(altoDeFilaValido(31)).toBe(32);
      expect(altoDeFilaValido(63)).toBe(62);
    });

    it('DEC-255: filasQueCaben divide el alto libre entre el alto de fila, entre 1 y 50', () => {
      expect(filasQueCaben(36 * 13 + 20, 36)).toBe(13);
      expect(filasQueCaben(36 * 13 - 1, 36)).toBe(12);
      expect(filasQueCaben(10, 36)).toBe(1);
      expect(filasQueCaben(36 * 80, 36)).toBe(50);
      expect(filasQueCaben(Number.NaN, 36)).toBe(1);
      expect(filasQueCaben(320, 10)).toBe(10); // alto pedido 10 se ajusta a 32
    });

    it('DEC-255: ajustar reparte el alto entre las filas; sin ajustar las filas miden su alto', async () => {
      expect(el().querySelector('ui-tabla')!.classList).not.toContain('ajustar');
      expect(filasPintadas()[0].style.height).toBe('36px');
      a.ajustar.set(true);
      await estable();
      expect(el().querySelector('ui-tabla')!.classList).toContain('ajustar');
      expect(filasPintadas()[0].style.height).toBe('');
      expect(filasPintadas()[0].style.minHeight).toBe('36px');
      // IT-500: con pocas filas no se estiran más de un cuarto de su alto.
      expect(filasPintadas()[0].style.maxHeight).toBe('45px');
    });

    it('una columna puede traer su propia plantilla de celda', async () => {
      a.columnas.update((c) => [
        ...c,
        { clave: 'x', encabezado: 'Marca', plantilla: a.insignia() },
      ]);
      await estable();
      expect(el().querySelector('.en-plantilla')?.textContent).toBe('A-00001!');
      expect(await violacionesAxe(el())).toEqual([]);
    });

    it('H2: una columna de fechas con hora reserva el ancho de su valor más largo; las demás, no', async () => {
      a.columnas.set([
        { clave: 'codigo', encabezado: 'Código', tipo: 'codigo' },
        { clave: 'desde', encabezado: 'Desde', valor: () => '2026-12-03 10:33' },
        { clave: 'vence', encabezado: 'Vence', peso: 2, valor: () => '03/12/26, 10:33' },
        { clave: 'texto', encabezado: 'Nota', valor: () => 'Ajuste de temporada' },
      ]);
      await estable();
      const plantilla = rejilla().getAttribute('style') ?? '';
      const columnas = plantilla.split('minmax(').slice(1);
      expect(columnas).toHaveLength(4);
      expect(columnas[0]).not.toContain('ch');
      expect(columnas[1].trim()).toBe(
        'max(calc(var(--space-12) * 2), calc(16ch + var(--space-6) + 2px)), 1fr)',
      );
      expect(columnas[2].trim()).toBe(
        'max(calc(var(--space-12) * 2), calc(15ch + var(--space-6) + 2px)), 2fr)',
      );
      expect(columnas[3]).not.toContain('ch');
    });

    const minimos = () =>
      (rejilla().getAttribute('style') ?? '')
        .split('minmax(')
        .slice(1)
        .map((c) => c.trim().replace(/;$/, ''));
    const chDe = (columna: string) =>
      Math.max(0, ...[...columna.matchAll(/calc\((\d+)ch/g)].map((m) => Number(m[1])));

    it('D11 (a): un encabezado largo reserva sus caracteres en ch; uno de más de 18 va en dos líneas', async () => {
      a.columnas.set([
        { clave: 'imp', encabezado: 'Importe sin impuestos', tipo: 'cifra', valor: () => '1.00' },
        { clave: 'reg', encabezado: 'Regularizado el', valor: () => 'x' },
        { clave: 'pr', encabezado: 'Punto de reorden', ordenable: true, valor: () => '1' },
      ]);
      await estable();
      const [imp, reg, pr] = minimos();
      // «Importe sin impuestos» (21) se divide en «Importe sin» / «impuestos»: 11 caracteres.
      expect(chDe(imp)).toBeGreaterThanOrEqual(caracteresDeEncabezado('Importe sin impuestos'));
      expect(caracteresDeEncabezado('Importe sin impuestos')).toBe(11);
      expect(chDe(reg)).toBeGreaterThanOrEqual('Regularizado el'.length);
      // Ordenable: además, el icono de orden.
      expect(chDe(pr)).toBeGreaterThanOrEqual('Punto de reorden'.length + 3);
      expect(imp.startsWith('max(')).toBe(true);
    });

    it('D11 (b): una cifra con $23,354.0000 reserva al menos 12 caracteres', async () => {
      a.columnas.set([
        { clave: 'c', encabezado: 'Costo', tipo: 'cifra', valor: () => '$23,354.0000' },
      ]);
      await estable();
      expect(chDe(minimos()[0])).toBeGreaterThanOrEqual(12);
    });

    it('D11 (c): una columna corta conserva su mínimo de hoy', async () => {
      a.columnas.set([
        { clave: 'c', encabezado: 'Código', tipo: 'codigo' },
        { clave: 'n', encabezado: 'Cant.', tipo: 'cifra', valor: () => '12' },
        { clave: 'acciones', encabezado: 'Acciones' },
      ]);
      await estable();
      expect(minimos()).toEqual([
        'calc(var(--space-12) * 2), 1fr)',
        'calc(var(--space-12) * 2), 1fr)',
        'calc(var(--space-12) * 4), 1fr)',
      ]);
    });

    it('D11 (d): una fecha con un encabezado largo suma el encabezado a su regla', async () => {
      a.columnas.set([
        {
          clave: 'v',
          encabezado: 'Vigente hasta la fecha de corte',
          valor: () => '2026-12-03 10:33',
        },
      ]);
      await estable();
      const [v] = minimos();
      expect(v).toContain('calc(var(--space-12) * 2), calc(16ch + var(--space-6) + 2px)');
      expect(chDe(v)).toBeGreaterThanOrEqual(16);
    });

    it('D11 (e): con 200 filas o más solo se miden las primeras 200', async () => {
      const filas = filasDe(250);
      const larga = '$999,999,999,999.0000';
      a.columnas.set([
        {
          clave: 'c',
          encabezado: 'Costo',
          tipo: 'cifra',
          valor: (f: Fila) => (f.id > 200 ? larga : '1.00'),
        },
      ]);
      a.filas.set(filas);
      await estable();
      expect(minimos()[0]).toBe('calc(var(--space-12) * 2), 1fr)');
    });

    it('D11: el encabezado se divide en líneas y nunca usa «…»', () => {
      const css = textoDeEstilos();
      expect(css).toMatch(
        /\.encabezado[^{},]*\s\.celda[^{}]*\{[^}]*white-space:\s*normal[^}]*text-overflow:\s*clip/,
      );
    });

    it('DEC-255: la tarjeta recorta a sus esquinas y el color del encabezado llega a las dos superiores', () => {
      const css = textoDeEstilos();
      expect(css).toMatch(
        /\[_nghost[^{}]*\]\s*\{[^}]*border-radius:\s*var\(--radius-lg\)[^}]*overflow:\s*hidden/,
      );
      expect(css).toMatch(/\.envoltura-encabezado[^{}]*\{[^}]*background:\s*var\(--surface-2\)/);
      expect(css).toMatch(
        /\.envoltura-encabezado[^{}]*\{[^}]*border-top-left-radius[^}]*border-top-right-radius/,
      );
      expect(css).toMatch(
        /\.encabezado[^{}]*\{[^}]*border-top-left-radius[^}]*border-top-right-radius/,
      );
      expect(css).not.toMatch(/nth-child\(even\)|nth-child\(2n\)/); // sin cebra
      const envoltura = el().querySelector('.envoltura-encabezado') as HTMLElement;
      expect(envoltura.querySelector('.encabezado')).not.toBeNull();
    });

    it('en pantallas angostas se desplaza en horizontal', () => {
      const css = textoDeEstilos();
      expect(css).toMatch(/\.contenedor[^{}]*\{[^}]*overflow-x:\s*auto/);
      expect(css).toMatch(/\.interior[^{}]*\{[^}]*min-width:\s*min-content/);
    });
  });

  describe('filas directas, sin lista virtual (DEC-255)', () => {
    it('no usa el visor virtual del CDK y pinta todas las filas', async () => {
      a.filas.set(filasDe(50));
      await estable();
      expect(el().querySelector('cdk-virtual-scroll-viewport')).toBeNull();
      expect(el().querySelector('.cuerpo')!.getAttribute('role')).toBe('rowgroup');
      expect(filasPintadas().length).toBe(50);
      expect(rejilla().getAttribute('aria-rowcount')).toBe('51');
      expect(await violacionesAxe(el())).toEqual([]);
    });
  });

  describe('selección', () => {
    it('sin selección: las filas no declaran aria-selected', () => {
      expect(filasPintadas()[0].hasAttribute('aria-selected')).toBe(false);
      expect(el().querySelector('input[type="checkbox"]')).toBeNull();
    });

    it('simple: el clic selecciona una fila y deselecciona la anterior', async () => {
      a.modo.set('simple');
      await estable();
      (filasPintadas()[1].querySelector('[role="gridcell"]') as HTMLElement).click();
      await estable();
      expect(a.seleccion).toEqual([2]);
      expect(filasPintadas()[1].getAttribute('aria-selected')).toBe('true');
      expect(filasPintadas()[1].classList).toContain('seleccionada');
      (filasPintadas()[2].querySelector('[role="gridcell"]') as HTMLElement).click();
      await estable();
      expect(a.seleccion).toEqual([3]);
      expect(filasPintadas()[1].getAttribute('aria-selected')).toBe('false');
      expect(await violacionesAxe(el())).toEqual([]);
    });

    it('la fila seleccionada no depende solo del color: lleva borde propio', () => {
      expect(textoDeEstilos()).toMatch(
        /seleccionada[^{}]*\{[^}]*border-left-color:\s*var\(--primary\)/,
      );
    });

    it('múltiple: una casilla nativa por fila, con nombre accesible', async () => {
      a.modo.set('multiple');
      await estable();
      const casillas = el().querySelectorAll<HTMLInputElement>('.cuerpo input[type="checkbox"]');
      expect(casillas.length).toBe(filasPintadas().length);
      expect(casillas[0].getAttribute('aria-label')).toBe('Seleccionar fila');
      casillas[0].click();
      casillas[2].click();
      await estable();
      expect(a.seleccion).toEqual([1, 3]);
      expect(rejilla().getAttribute('aria-multiselectable')).toBe('true');
      casillas[0].click();
      await estable();
      expect(a.seleccion).toEqual([3]);
      expect(await violacionesAxe(el())).toEqual([]);
    });

    it('H-2: en múltiple el cuerpo es una sola parada con Tab (casillas de fila fuera del orden)', async () => {
      a.modo.set('multiple');
      await estable();
      const paradas = Array.from(
        el().querySelectorAll<HTMLElement>(
          '.cuerpo input, .cuerpo button, .cuerpo a[href], .cuerpo [tabindex]',
        ),
      ).filter((x) => x.getAttribute('tabindex') !== '-1');
      expect(paradas).toEqual([]);
      expect(rejilla().getAttribute('tabindex')).toBe('0');
      // La casilla de «todas» sí es parada, y las de fila siguen siendo clicables.
      expect(el().querySelector('.encabezado input')!.hasAttribute('tabindex')).toBe(false);
      (el().querySelector('.cuerpo input') as HTMLInputElement).click();
      await estable();
      expect(a.seleccion).toEqual([1]);
    });

    it('múltiple: la casilla del encabezado marca y desmarca todas, y queda mixta con algunas', async () => {
      a.modo.set('multiple');
      await estable();
      const todas = el().querySelector('.encabezado input[type="checkbox"]') as HTMLInputElement;
      todas.click();
      await estable();
      expect(a.seleccion).toHaveLength(25);
      expect(todas.checked).toBe(true);
      (el().querySelector('.cuerpo input[type="checkbox"]') as HTMLInputElement).click();
      await estable();
      expect(a.seleccion).toHaveLength(24);
      expect(todas.indeterminate).toBe(true);
      todas.click();
      await estable();
      expect(a.seleccion).toHaveLength(25);
      todas.click();
      await estable();
      expect(a.seleccion).toEqual([]);
    });
  });

  describe('teclado (criterio 5)', () => {
    it('es una sola parada con Tab y al enfocar la primera fila queda activa', async () => {
      expect(rejilla().getAttribute('tabindex')).toBe('0');
      rejilla().focus();
      await estable();
      expect(document.activeElement).toBe(rejilla());
      expect(filasPintadas()[0].classList).toContain('activa');
      expect(rejilla().getAttribute('aria-activedescendant')).toBe(filasPintadas()[0].id);
    });

    it('flecha abajo y arriba mueven la fila activa sin salir de los extremos', async () => {
      rejilla().focus();
      await estable();
      await tecla('ArrowDown');
      await tecla('ArrowDown');
      expect(filasPintadas()[2].classList).toContain('activa');
      expect(rejilla().getAttribute('aria-activedescendant')).toBe(filasPintadas()[2].id);
      await tecla('ArrowUp');
      expect(filasPintadas()[1].classList).toContain('activa');
      await tecla('ArrowUp');
      await tecla('ArrowUp');
      expect(filasPintadas()[0].classList).toContain('activa');
    });

    it('Inicio, Fin, RePág y AvPág mueven la fila activa y la llevan a la vista', async () => {
      a.filas.set(filasDe(50));
      await estable();
      rejilla().focus();
      await estable();
      visibles.length = 0;
      await tecla('End');
      expect(filasPintadas()[49].classList).toContain('activa');
      expect(rejilla().getAttribute('aria-activedescendant')).toBe(filasPintadas()[49].id);
      expect(visibles.at(-1)).toBe('49');
      await tecla('Home');
      expect(filasPintadas()[0].classList).toContain('activa');
      expect(visibles.at(-1)).toBe('0');
      await tecla('PageDown');
      const salto = filasPintadas().findIndex((r) => r.classList.contains('activa'));
      expect(salto).toBeGreaterThan(1);
      await tecla('PageUp');
      expect(filasPintadas()[0].classList).toContain('activa');
      expect(await violacionesAxe(el())).toEqual([]);
    });

    it('Enter emite activar con la fila activa', async () => {
      rejilla().focus();
      await estable();
      await tecla('ArrowDown');
      await tecla('Enter');
      expect(a.activados).toEqual([2]);
    });

    it('doble clic en una fila también activa', async () => {
      filasPintadas()[3]
        .querySelector('[role="gridcell"]')!
        .dispatchEvent(new MouseEvent('dblclick', { bubbles: true }));
      expect(a.activados).toEqual([4]);
    });

    it('Espacio selecciona en modo simple', async () => {
      a.modo.set('simple');
      await estable();
      rejilla().focus();
      await estable();
      await tecla('ArrowDown');
      const evento = new KeyboardEvent('keydown', { key: ' ', bubbles: true, cancelable: true });
      rejilla().dispatchEvent(evento);
      await estable();
      expect(evento.defaultPrevented).toBe(true);
      expect(a.seleccion).toEqual([2]);
    });

    it('Espacio marca y desmarca en modo múltiple', async () => {
      a.modo.set('multiple');
      await estable();
      rejilla().focus();
      await estable();
      await tecla(' ');
      expect(a.seleccion).toEqual([1]);
      await tecla('ArrowDown');
      await tecla(' ');
      expect(a.seleccion).toEqual([1, 2]);
      await tecla('ArrowUp');
      await tecla(' ');
      expect(a.seleccion).toEqual([2]);
    });

    it('sin selección, Espacio no hace nada', async () => {
      rejilla().focus();
      await estable();
      await tecla(' ');
      expect(a.seleccion).toEqual([]);
    });

    it('IT-747: si la lista se acorta y el registro activo sigue, la activa es ese registro, no la posición', async () => {
      rejilla().focus();
      await estable();
      await tecla('End');
      a.filas.set(filasDe(3));
      await estable();
      // El registro 25 ya no está: no se queda activa otra fila por posición.
      expect(el().querySelector('.fila.activa')).toBeNull();
    });
  });

  describe('fila activa persistente (IT-747)', () => {
    const celda = (i: number) =>
      filasPintadas()[i].querySelector('[role="gridcell"]') as HTMLElement;
    const clic = async (i: number) => {
      celda(i).click();
      await estable();
    };
    const activas = () => filasPintadas().filter((r) => r.classList.contains('activa'));
    const idsActivos = () => activas().map((r) => r.querySelector('.celda')?.textContent?.trim());

    it('AC-747-1: un clic deja activa la fila aunque la tabla no sea seleccionable, sin foco y sin marcar selección', async () => {
      expect(a.modo()).toBe('ninguna');
      await clic(2);
      (document.activeElement as HTMLElement | null)?.blur();
      await estable();
      expect(activas().length).toBe(1);
      expect(filasPintadas()[2].classList).toContain('activa');
      expect(filasPintadas()[2].getAttribute('aria-current')).toBe('true');
      expect(filasPintadas()[2].classList).not.toContain('seleccionada');
      expect(filasPintadas()[2].hasAttribute('aria-selected')).toBe(false);
      expect(a.seleccion).toEqual([]);
      expect(el().querySelectorAll('[aria-current]').length).toBe(1);
    });

    it('AC-747-2: el clic en otra fila mueve la activa; en simple la activa y la seleccionada coinciden', async () => {
      a.modo.set('simple');
      await estable();
      await clic(1);
      await clic(4);
      expect(idsActivos()).toEqual(['A-00005']);
      expect(a.seleccion).toEqual([5]);
      expect(filasPintadas()[4].getAttribute('aria-selected')).toBe('true');
    });

    it('AC-747-3: al reordenar la lista la activa es el mismo registro, no la misma posición', async () => {
      await clic(0); // registro 1
      a.filas.set([...filasDe(25)].reverse());
      await estable();
      expect(idsActivos()).toEqual(['A-00001']);
      expect(filasPintadas()[24].classList).toContain('activa');
      expect(filasPintadas()[0].classList).not.toContain('activa');
    });

    it('AC-747-4: el teclado continúa desde el registro activo tras reordenar', async () => {
      await clic(0);
      a.filas.set([...filasDe(25)].reverse());
      await estable();
      rejilla().focus();
      await tecla('ArrowUp');
      expect(idsActivos()).toEqual(['A-00002']);
    });

    it('AC-747-5: un filtro que quita el registro limpia la activa y al volver no reaparece sola', async () => {
      await clic(3); // registro 4
      a.filas.set(filasDe(25).filter((x) => x.id > 10));
      await estable();
      expect(activas().length).toBe(0);
      expect(el().querySelector('[aria-current]')).toBeNull();
      a.filas.set(filasDe(25));
      await estable();
      expect(activas().length).toBe(0);
    });

    it('AC-747-6: un filtro que deja el registro lo conserva en su nueva posición', async () => {
      await clic(12); // registro 13
      a.filas.set(filasDe(25).filter((x) => x.id > 10));
      await estable();
      expect(idsActivos()).toEqual(['A-00013']);
      expect(filasPintadas()[2].classList).toContain('activa');
    });

    it('AC-747-7: paginar fuera y volver: fuera no hay activa; el registro de una página que sigue visible se conserva', async () => {
      const todas = filasDe(25);
      a.filas.set(todas.slice(0, 10));
      await estable();
      await clic(6); // registro 7
      a.filas.set(todas.slice(5, 15)); // la «página» siguiente aún lo trae
      await estable();
      expect(idsActivos()).toEqual(['A-00007']);
      a.filas.set(todas.slice(10, 20));
      await estable();
      expect(activas().length).toBe(0);
    });

    it('AC-747-8: releer con cargando y filas vacías no pierde la activa; al volver el registro sigue activo', async () => {
      await clic(2);
      a.cargando.set(true);
      a.filas.set([]);
      await estable();
      a.filas.set(filasDe(25));
      a.cargando.set(false);
      await estable();
      expect(idsActivos()).toEqual(['A-00003']);
    });

    it('AC-747-9: la fila activa la dibuja el estilo sin necesitar foco y va después del hover', () => {
      const css = textoDeEstilos().replace(/\[_ngcontent-[^\]]*\]/g, '');
      const regla = css.match(/\.fila\.activa(?::hover)?\s*\{[^}]*\}/);
      expect(regla?.[0]).toMatch(/background:\s*var\(--primary-soft\)/);
      // No depende solo del color: marco y franja interiores.
      expect(regla?.[0]).toMatch(
        /background-size:\s*var\(--space-1\) 100%[^}]*outline:\s*1px solid var\(--primary\)/,
      );
      expect(regla?.[0]).not.toMatch(/focus/);
      expect(css).toMatch(/\.fila\.activa:hover/);
      const donde = (re: RegExp) => css.search(re);
      expect(donde(/\.fila\.activa(?::hover)?\s*[,{]/)).toBeGreaterThan(donde(/\.fila:hover\s*\{/));
      expect(donde(/\.fila\.activa(?::hover)?\s*[,{]/)).toBeGreaterThan(
        donde(/\.fila\.seleccionada\s*\{/),
      );
    });

    it('AC-747-10: la tabla con una activa pasa axe', async () => {
      a.modo.set('simple');
      await estable();
      await clic(1);
      expect(await violacionesAxe(el())).toEqual([]);
    });
  });

  describe('orden', () => {
    it('el botón del encabezado cicla ascendente, descendente y sin orden, y lo declara con aria-sort', async () => {
      const cabecera = () => el().querySelectorAll<HTMLElement>('[role="columnheader"]');
      const boton = () => cabecera()[0].querySelector('button') as HTMLButtonElement;
      expect(cabecera()[0].getAttribute('aria-sort')).toBe('none');
      expect(cabecera()[1].hasAttribute('aria-sort')).toBe(false);
      boton().click();
      await estable();
      expect(a.orden).toEqual({ clave: 'codigo', direccion: 'ascendente' });
      expect(cabecera()[0].getAttribute('aria-sort')).toBe('ascending');
      boton().click();
      await estable();
      expect(a.orden).toEqual({ clave: 'codigo', direccion: 'descendente' });
      expect(cabecera()[0].getAttribute('aria-sort')).toBe('descending');
      boton().click();
      await estable();
      expect(a.orden).toBeNull();
      expect(cabecera()[0].getAttribute('aria-sort')).toBe('none');
      expect(await violacionesAxe(el())).toEqual([]);
    });

    it('ordenar por otra columna empieza ascendente', async () => {
      el().querySelectorAll<HTMLButtonElement>('.encabezado button')[0].click();
      await estable();
      el().querySelectorAll<HTMLButtonElement>('.encabezado button')[1].click();
      await estable();
      expect(a.orden).toEqual({ clave: 'precio', direccion: 'ascendente' });
    });

    it('el botón de orden no activa ni selecciona filas', async () => {
      a.modo.set('simple');
      await estable();
      el().querySelector<HTMLButtonElement>('.encabezado button')!.click();
      await estable();
      expect(a.seleccion).toEqual([]);
      expect(a.activados).toEqual([]);
    });
  });

  describe('cargando', () => {
    it('muestra el esqueleto, anuncia ocupado y no dibuja filas', async () => {
      a.cargando.set(true);
      await estable();
      expect(el().querySelector('ui-esqueleto')).not.toBeNull();
      expect(el().querySelectorAll('ui-esqueleto .barra')).toHaveLength(6);
      expect(rejilla().getAttribute('aria-busy')).toBe('true');
      expect(filasPintadas()).toHaveLength(0);
      expect(rejilla().hasAttribute('tabindex')).toBe(false);
      // El encabezado no se estira: el esqueleto queda justo debajo.
      expect(rejilla().classList).toContain('sin-filas');
      expect(textoDeEstilos()).toMatch(/\.interior\.sin-filas[^{}]*\{[^}]*flex:\s*none/);
      expect(await violacionesAxe(el())).toEqual([]);
      a.cargando.set(false);
      await estable();
      expect(el().querySelector('ui-esqueleto')).toBeNull();
      expect(filasPintadas().length).toBeGreaterThan(0);
    });
  });

  describe('releyendo con las filas conservadas (IT-095)', () => {
    it('no quita filas ni la parada de Tab, el foco se queda y anuncia ocupado', async () => {
      a.conservar.set(true);
      await estable();
      rejilla().focus();
      a.cargando.set(true);
      await estable();
      expect(rejilla().getAttribute('aria-busy')).toBe('true');
      expect(rejilla().getAttribute('tabindex')).toBe('0');
      expect(document.activeElement).toBe(rejilla());
      expect(filasPintadas().length).toBeGreaterThan(0);
      expect(el().querySelector('ui-esqueleto')).toBeNull();
      expect(await violacionesAxe(el())).toEqual([]);
    });

    it('sin filas que conservar muestra el esqueleto', async () => {
      a.conservar.set(true);
      a.filas.set([]);
      a.cargando.set(true);
      await estable();
      expect(el().querySelector('ui-esqueleto')).not.toBeNull();
      expect(el().querySelector('ui-estado-vacio')).toBeNull();
    });
  });

  describe('vacía', () => {
    it('ofrece la siguiente acción y la emite', async () => {
      a.filas.set([]);
      await estable();
      const vacio = el().querySelector('ui-estado-vacio') as HTMLElement;
      expect(vacio.textContent).toContain('Sin artículos');
      const boton = vacio.querySelector('button') as HTMLButtonElement;
      expect(boton.textContent).toContain('Agregar el primero');
      boton.click();
      expect(a.accionesVacio).toBe(1);
      expect(rejilla().hasAttribute('tabindex')).toBe(false);
      expect(await violacionesAxe(el())).toEqual([]);
    });

    it('D13: sin texto de acción no queda un botón vacío en el árbol de accesibilidad', async () => {
      a.filas.set([]);
      a.accion.set('');
      await estable();
      const boton = el().querySelector('ui-estado-vacio button') as HTMLButtonElement;
      expect(boton.style.display).toBe('none');
      expect(await violacionesAxe(el())).toEqual([]);
    });

    for (const v of ['sin-datos', 'sin-resultados', 'error'] as VarianteVacioTabla[]) {
      it(`variante ${v}: axe sin violaciones`, async () => {
        a.filas.set([]);
        a.variante.set(v);
        await estable();
        expect(el().querySelector('ui-estado-vacio')?.getAttribute('data-variante')).toBe(v);
        expect(await violacionesAxe(el())).toEqual([]);
      });
    }

    it('con filas no muestra el estado vacío', () => {
      expect(el().querySelector('ui-estado-vacio')).toBeNull();
    });
  });
});
