import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { BarChart, LineChart, PieChart } from 'echarts/charts';
import { GridComponent, LegendComponent, TooltipComponent } from 'echarts/components';
import * as echarts from 'echarts/core';
import { EChartsCoreOption } from 'echarts/core';
import { CanvasRenderer } from 'echarts/renderers';
import { NgxEchartsDirective, provideEchartsCore } from 'ngx-echarts';

echarts.use([BarChart, LineChart, PieChart, GridComponent, LegendComponent, TooltipComponent, CanvasRenderer]);

@Component({
  selector: 'app-chart-panel',
  imports: [NgxEchartsDirective],
  providers: [provideEchartsCore({ echarts })],
  template: `
    <div
      class="chart"
      echarts
      [options]="options()"
      [autoResize]="true"
      [style.height.px]="height()"
      (chartClick)="chartClick.emit($event)"
    ></div>
  `,
  styles: `
    .chart {
      width: 100%;
      height: 260px;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ChartPanel {
  readonly options = input.required<EChartsCoreOption>();
  readonly height = input(260);
  readonly chartClick = output<unknown>();
}
