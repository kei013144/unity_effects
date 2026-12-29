#ifndef ENDLESS_RANDOM_INCLUDED
#define ENDLESS_RANDOM_INCLUDED

// マスの番号ごとに決まった、0 〜 1 のばらばらな値を返す
float Random(int2 cell, uint seed)
{
    uint n = uint(cell.x) * 1597334677u ^ uint(cell.y) * 3812015801u ^ seed * 2798796415u;
    n = (n ^ n >> 16) * 2246822507u;
    n = (n ^ n >> 13) * 3266489909u;
    n ^= n >> 16;
    return (n >> 8) / 16777216.0;
}

#endif
