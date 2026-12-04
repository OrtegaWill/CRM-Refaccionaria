import { CdkVirtualScrollViewport } from '@angular/cdk/scrolling';
import { Component, TemplateRef, signal, viewChild } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { violacionesAxe } from '../pruebas/axe';
import { textoDeEstilos } from '../pruebas/estilos';
import {
  ClaveFila,
  ColumnaTabla,
  ModoSeleccion,
  OrdenTabla,
  Tabla,
  VarianteVacioTabla,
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
        [varianteVacio]="variante()"
        tituloVacio="Sin artículos"
        accionVacio="Agregar el primero"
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
  readonly altoFila = signal(56);
  readonly variante = signal<VarianteVacioTabla>('sin-datos');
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

/** jsdom no mide: se le dice al CDK que la lista visible mide 560 px (10 filas de 56). */
function simularMedidas() {
  const alto = Object.getOwnPropertyDescriptor(Element.prototype, 'clientHeight');
  const ancho = Object.getOwnPropertyDescriptor(HTMLElement.prototype, 'offsetWidth');
  Object.defineProperty(Element.prototype, 'clientHeight', {
    configurable: true,
    get(this: Element) {
      return this.tagName === 'CDK-VIRTUAL-SCROLL-VIEWPORT' ? 560 : 0;
    },
  });
  Object.defineProperty(HTMLElement.prototype, 'offsetWidth', { configurable: true, get: () => 1 });
  // jsdom no implementa scrollTo: se imita con scrollTop y el evento scroll.
  Element.prototype.scrollTo = function (this: Element, opciones?: ScrollToOptions | number) {
    const top = typeof opciones === 'object' ? (opciones.top ?? 0) : 0;
    this.scrollTop = top;
    this.dispatchEvent(new Event('scroll'));
  } as Element['scrollTo'];
  return () => {
    delete (Element.prototype as unknown as Record<string, unknown>)['scrollTo'];
    if (alto) Object.defineProperty(Element.prototype, 'clientHeight', alto);
    if (ancho) Object.defineProperty(HTMLElement.prototype, 'offsetWidth', ancho);
    else delete (HTMLElement.prototype as unknown as Record<string, unknown>)['offsetWidth'];
  };
}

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
    // La lista virtual del CDK se actualiza en el siguiente cuadro de animación.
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

    it('las filas miden lo configurado y se ajustan al rango de 50 a 62 px', async () => {
      expect(filasPintadas()[0].style.height).toBe('56px');
      a.altoFila.set(80);
      await estable();
      expect(filasPintadas()[0].style.height).toBe('62px');
      a.altoFila.set(10);
      await estable();
      expect(filasPintadas()[0].style.height).toBe('50px');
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

    it('H-1: encabezado y visor reservan el mismo hueco de barra de desplazamiento', () => {
      const css = textoDeEstilos();
      expect(css).toMatch(/\.envoltura-encabezado[^{}]*\{[^}]*scrollbar-gutter:\s*stable/);
      expect(css).toMatch(/\.cuerpo[^{}]*\{[^}]*scrollbar-gutter:\s*stable/);
      const envoltura = el().querySelector('.envoltura-encabezado') as HTMLElement;
      expect(envoltura.querySelector('.encabezado')).not.toBeNull();
      expect(el().querySelector('cdk-virtual-scroll-viewport')!.classList).toContain('cuerpo');
    });

    it('en pantallas angostas se desplaza en horizontal', () => {
      const css = textoDeEstilos();
      expect(css).toMatch(/\.contenedor[^{}]*\{[^}]*overflow-x:\s*auto/);
      expect(css).toMatch(/\.interior[^{}]*\{[^}]*min-width:\s*min-content/);
    });
  });

  describe('lista virtual (criterio 5)', () => {
    it('con 10,000 filas solo se dibujan las visibles', async () => {
      a.filas.set(filasDe(10000));
      await estable();
      const n = filasPintadas().length;
      expect(n).toBeGreaterThanOrEqual(10);
      expect(n).toBeLessThan(40);
      expect(rejilla().getAttribute('aria-rowcount')).toBe('10001');
      expect(el().querySelectorAll('[role="gridcell"]').length).toBeLessThan(40 * 3);
      expect(await violacionesAxe(el())).toEqual([]);
    });

    it('al desplazarse se dibujan otras filas, siempre pocas', async () => {
      a.filas.set(filasDe(10000));
      await estable();
      // La lista virtual dibuja en el siguiente cuadro: en un ejecutor lento tarda más de 25 ms (IT-019, CI).
      await vi.waitFor(async () => {
        // Se repite el desplazamiento: si el CDK aún no había medido el visor, ignora el primero.
        const vp = f.debugElement.query(By.directive(CdkVirtualScrollViewport))
          .componentInstance as CdkVirtualScrollViewport;
        vp.checkViewportSize();
        vp.scrollToOffset(56 * 5000);
        await estable();
        const indices = filasPintadas().map((r) => Number(r.dataset['indice']));
        expect(indices.length).toBeLessThan(40);
        expect(Math.min(...indices)).toBeGreaterThan(4000);
      });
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

    it('Inicio, Fin, RePág y AvPág, con la fila activa siempre dibujada', async () => {
      a.filas.set(filasDe(10000));
      await estable();
      rejilla().focus();
      await estable();
      // Cada salto espera a que la lista virtual dibuje la fila activa (cuadro siguiente; más lento en la CI).
      const activa = (i: string, tecleo?: string) =>
        vi.waitFor(async () => {
          if (tecleo) {
            f.debugElement
              .query(By.directive(CdkVirtualScrollViewport))
              .injector.get(CdkVirtualScrollViewport)
              .checkViewportSize();
            await tecla(tecleo);
            await estable();
          }
          const fila = filasPintadas().find((r) => r.dataset['indice'] === i);
          expect(fila?.classList).toContain('activa');
          return fila;
        });
      const ultima = await activa('9999', 'End');
      await vi.waitFor(() =>
        expect(rejilla().getAttribute('aria-activedescendant')).toBe(ultima?.id),
      );
      await activa('0', 'Home');
      await tecla('PageDown');
      await activa('9');
      await tecla('PageUp');
      await activa('0');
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

    it('si la lista se acorta, la fila activa no queda fuera', async () => {
      rejilla().focus();
      await estable();
      await tecla('End');
      a.filas.set(filasDe(3));
      await estable();
      expect(filasPintadas()[2].classList).toContain('activa');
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
