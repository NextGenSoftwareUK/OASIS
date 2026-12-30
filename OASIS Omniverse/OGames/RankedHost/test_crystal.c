#include "crystal_host.h"
#include <assert.h>
int main(int argc,char **argv)
{
    if (argc!=3) return 2;
    ow_crystal item={"11111111-1111-4111-8111-111111111111","22222222-2222-4222-8222-222222222222"};
    const char *other="33333333-3333-4333-8333-333333333333";
    assert(!ow_crystal_id("00000000-0000-0000-0000-000000000000"));
    assert(!ow_crystal_id("../bad"));
    assert(ow_send_crystal(argv[1],&item,other)==OW_CRYSTAL_REVIEW);
    ow_crystal_state state=ow_send_crystal(argv[1],&item,item.guide);
    if (!strcmp(argv[2],"queue")) assert(state==OW_CRYSTAL_QUEUED);
    else if (!strcmp(argv[2],"saved")) assert(state==OW_CRYSTAL_DELIVERED);
    else if (!strcmp(argv[2],"review")) assert(state==OW_CRYSTAL_REVIEW);
    else return 2;
    assert(ow_send_crystal(argv[1],&item,item.guide)==state);
    item.guide=other;
    assert(ow_send_crystal(argv[1],&item,other)==OW_CRYSTAL_REVIEW);
    return 0;
}
