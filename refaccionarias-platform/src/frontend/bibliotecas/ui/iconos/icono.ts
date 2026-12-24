import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  Renderer2,
  ViewEncapsulation,
  computed,
  effect,
  inject,
  input,
} from '@angular/core';
import type { LucideIconData } from '@lucide/angular';

/**
 * Icono que reciben `ui-boton` y `ui-campo`: los datos de un icono de Lucide o el componente de icono (que los trae en su
 * propiedad estática `icon`). Sin nombres sueltos: la aplicación no registra iconos por nombre.
 */
export type IconoUi = LucideIconData | { readonly icon: LucideIconData };

const SVG = 'http://www.w3.org/2000/svg';

function datosDe(icono: IconoUi): LucideIconData {
  return 'node' in icono ? icono : icono.icon;
}

/**
 * Dibuja un icono de Lucide sin importar valores de `@lucide/angular` (IT-882, DEC-317). Ese paquete es un solo módulo:
 * cualquier importe desde el paquete inicial mete en él todos los iconos que usa la aplicación (~115 kB). Este componente
 * produce el mismo SVG que `LucideDynamicIcon` con la configuración por omisión: mismos atributos del `<svg>`, mismas clases
 * (`lucide lucide-<nombre>` y las de sus alias) y los mismos hijos, sin la `key` interna. Solo se importa el tipo.
 */
@Component({
  // Mejora un `<svg>` nativo, como `button[uiBoton]`: un elemento envolvente cambiaría el acomodo del icono.
  // eslint-disable-next-line @angular-eslint/component-selector
  selector: 'svg[uiIcono]',
  template: '',
  changeDetection: ChangeDetectionStrategy.OnPush,
  encapsulation: ViewEncapsulation.None,
  host: {
    xmlns: SVG,
    fill: 'none',
    stroke: 'currentColor',
    'stroke-width': '2',
    'stroke-linecap': 'round',
    'stroke-linejoin': 'round',
    '[attr.class]': 'clase()',
    '[attr.width]': 'size()',
    '[attr.height]': 'size()',
    '[attr.viewBox]': 'caja()',
    'aria-hidden': 'true',
  },
})
export class Icono {
  readonly uiIcono = input.required<IconoUi>();
  /** Ancho y alto, como `size` de Lucide (p. ej. `1.15em`). */
  readonly size = input<string | number>(24);

  private readonly datos = computed(() => datosDe(this.uiIcono()));
  protected readonly clase = computed(() => {
    const d = this.datos();
    const nombres = [d.name, ...(d.aliases ?? [])].filter((n) => typeof n === 'string' && n.trim());
    return [...new Set(['lucide', ...nombres.map((n) => `lucide-${n}`)])].join(' ');
  });
  protected readonly caja = computed(() => {
    const d = this.datos();
    return `0 0 ${d.size ?? d.width ?? 24} ${d.size ?? d.height ?? 24}`;
  });

  constructor() {
    const anfitrion = inject<ElementRef<SVGSVGElement>>(ElementRef).nativeElement;
    const r = inject(Renderer2);
    effect(() => {
      const nodos = this.datos().node;
      for (const hijo of Array.from(anfitrion.childNodes)) r.removeChild(anfitrion, hijo);
      for (const [nombre, atributos] of nodos) {
        const el = r.createElement(nombre, SVG) as Element;
        for (const [clave, valor] of Object.entries(atributos)) {
          if (clave !== 'key' && valor != null) r.setAttribute(el, clave, String(valor));
        }
        r.appendChild(anfitrion, el);
      }
    });
  }
}
