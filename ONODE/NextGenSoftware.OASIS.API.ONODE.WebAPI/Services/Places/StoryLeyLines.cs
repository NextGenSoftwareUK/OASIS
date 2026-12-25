using System;

// The two fictional paths in Unity's LeyLineMap, measured in local metres.
internal static class StoryLeyLines
{
        static readonly double[][,] Paths =
        {
            new double[,] {
                {50.1164,-5.4778}, {50.6035,-4.1602}, {51.0702,-2.9162},
                {51.1445,-2.6986}, {51.4286,-1.8542}, {52.0478,-0.0238}, {52.2434,0.7200}
            },
            new double[,] {
                {51.7711,-10.5406}, {50.1164,-5.4778}, {48.6361,-1.5115},
                {45.0964,7.3424}, {41.7085,15.9545}, {36.5487,27.8460}, {32.8272,34.9707}
            }
        };
    public static bool Contains(double lat,double lon)
    {
        const double metres=111195;
        var east=metres*Math.Cos(lat*Math.PI/180);
        foreach(var path in Paths)
        for(int i=1;i<path.GetLength(0);i++)
        {
            double x=(path[i-1,1]-lon)*east,y=(path[i-1,0]-lat)*metres;
            double dx=(path[i,1]-path[i-1,1])*east,dy=(path[i,0]-path[i-1,0])*metres;
            var t=Math.Clamp(-(x*dx+y*dy)/(dx*dx+dy*dy),0d,1d);
            x+=t*dx; y+=t*dy;
            if(x*x+y*y<=400) return true;
        }
        return false;
    }
}
