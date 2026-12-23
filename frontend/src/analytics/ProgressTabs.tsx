import { NavLink } from "react-router-dom";
import { ChartNoAxesCombined, Dumbbell } from "lucide-react";
export default function ProgressTabs() {
  return (
    <nav className="progress-tabs" aria-label="Vistas de progreso">
      <NavLink to="/progress/evolution">
        <ChartNoAxesCombined size={17} />
        Evolución
      </NavLink>
      <NavLink end to="/progress">
        <Dumbbell size={17} />
        Fuerza
      </NavLink>
    </nav>
  );
}
