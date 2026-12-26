using MapsterMapper;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Regira.DAL.Paging;
using Regira.Entities.Models;
using Regira.Entities.QueryBuilders.Abstractions;
using Regira.Entities.Services;
using Regira.Entities.Services.Abstractions;
using Regira.Fleet.Identity.Data;
using Regira.Fleet.Identity.Models.Users;
using Regira.Fleet.Identity.Models.Users.Claims;

namespace Regira.Fleet.Identity.Entities.Users;

public class FleetUserRepository(AccountsContextBase dbContext, UserManager<FleetUser> userManager, IEnumerable<IFilteredQueryBuilder<FleetUser, string, FleetUserSearchObject>> queryFilters, IMapper mapper)
    : IEntityRepository<FleetUserModel, string, FleetUserSearchObject, EntitySortBy, FleetUserIncludes>
{
    protected AccountsContextBase DbContext => dbContext;

    public async Task<FleetUserModel?> Details(string id, CancellationToken cancellationToken = default)
    {
        var item = await GetItem(id, cancellationToken);
        return item != null ? mapper.Map<FleetUserModel>(item) : null;
    }
    public async Task<IList<FleetUserModel>> List(IList<FleetUserSearchObject?> searchObjects, IList<EntitySortBy> sortBy, FleetUserIncludes? includes = null, PagingInfo? pagingInfo = null, CancellationToken cancellationToken = default)
    {
        IQueryable<FleetUser> query = Query(dbContext.Users, searchObjects, includes, pagingInfo);
        var items = await query
            .AsNoTrackingWithIdentityResolution()
            .ToListAsync(cancellationToken);
        return mapper.Map<List<FleetUserModel>>(items);
    }
    public Task<IList<FleetUserModel>> List(FleetUserSearchObject? so = null, PagingInfo? pagingInfo = null, CancellationToken cancellationToken = default)
        => List([so], [], null, pagingInfo, cancellationToken);


    public Task<IList<FleetUserModel>> List(object? so = null, PagingInfo? pagingInfo = null, CancellationToken cancellationToken = default)
        => List([Convert(so)], [], null, pagingInfo, cancellationToken);
    public Task<long> Count(IList<FleetUserSearchObject?> searchObjects, CancellationToken cancellationToken = default)
    {
        var query = Filter(dbContext.Users, searchObjects.Select(Convert).ToList());
        return query.LongCountAsync(cancellationToken);
    }
    public Task<long> Count(object? so, CancellationToken cancellationToken = default)
        => Count([Convert(so)], cancellationToken);
    public Task<long> Count(FleetUserSearchObject? so, CancellationToken cancellationToken = default)
        => Count([so], cancellationToken);

    public Task<FleetUser?> GetItem(string id, CancellationToken cancellationToken = default)
    {
        return AddIncludes(dbContext.Users, FleetUserIncludes.All)
            .AsNoTrackingWithIdentityResolution()
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }
    public IQueryable<FleetUser> Filter(IQueryable<FleetUser> query, FleetUserSearchObject? so, CancellationToken cancellationToken = default)
    {
        foreach (var filter in queryFilters)
        {
            query = filter.Build(query, so);
        }

        return query;
    }
    public IQueryable<FleetUser> Filter(IQueryable<FleetUser> query, IList<FleetUserSearchObject?> searchObjects, CancellationToken cancellationToken = default)
        // an empty list filters as one null search object, so the registered filters always run
        => (searchObjects.Count == 0 ? [null] : searchObjects)
            .Select(so => Filter(query, so))
            .Aggregate((a, b) => a.Union(b));
    public IQueryable<FleetUser> AddIncludes(IQueryable<FleetUser> query, FleetUserIncludes? includes, CancellationToken cancellationToken = default)
    {
        if (includes != null)
        {
            if (includes.Value.HasFlag(FleetUserIncludes.UserClaims))
            {
                query = query.Include(x => x.UserClaims);
            }
            if (includes.Value.HasFlag(FleetUserIncludes.TenantClaims))
            {
                query = query.Include(x => x.TenantClaims!)
                    .ThenInclude(x => x.Tenant);
            }
        }

        return query;
    }
    public virtual IQueryable<FleetUser> Query(IQueryable<FleetUser> query, IList<FleetUserSearchObject?> searchObjects, FleetUserIncludes? includes, PagingInfo? pagingInfo, CancellationToken cancellationToken = default)
    {
        var filteredQuery = Filter(query, searchObjects);
        var sortedQuery = filteredQuery.OrderBy(x => x.UserName);
        var pagedQuery = sortedQuery.PageQuery(pagingInfo);
        var includingQuery = AddIncludes(pagedQuery, includes);

        return includingQuery;
    }


    public async Task Add(FleetUserModel model, CancellationToken cancellationToken = default)
    {
        PrepareItem(model, null, cancellationToken);
        var item = mapper.Map<FleetUser>(model);
        var result = string.IsNullOrWhiteSpace(item.NewPassword)
            ? await userManager.CreateAsync(item)
            : await userManager.CreateAsync(item, item.NewPassword);
        ThrowIfRefused(result, model);
        await Modify(model, item);
    }
    public async Task<FleetUserModel?> Modify(FleetUserModel model, CancellationToken cancellationToken = default)
    {
        var original = await GetItem(model.Id, cancellationToken);
        if (original != null)
        {
            PrepareItem(model, original, cancellationToken);
            await Modify(model, original);
            await UpdateUser(model, original);

            return model;
        }

        return null;
    }
    public async Task Save(FleetUserModel model, CancellationToken cancellationToken = default)
    {
        var original = await GetItem(model.Id, cancellationToken);
        if (original != null)
        {
            PrepareItem(model, original, cancellationToken);
            await Modify(model, original);
            await UpdateUser(model, original);
        }
        else
        {
            await Add(model, cancellationToken);
        }
    }

    public async Task Remove(FleetUserModel item, CancellationToken cancellationToken = default)
    {
        var user = await userManager.FindByIdAsync(item.Id);
        if (user != null)
        {
            ThrowIfRefused(await userManager.DeleteAsync(user), item);
        }
    }

    public void PrepareItem(FleetUserModel model, FleetUser? original, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(model.Id))
        {
            model.Id = Guid.NewGuid().ToString();
        }

        if (original != null)
        {
            dbContext.Entry(original).CurrentValues.SetValues(model);
        }
        if (model.UserClaims?.Any() == true)
        {
            foreach (var claim in model.UserClaims)
            {
                claim.UserId = model.Id;
            }
        }
        if (model.TenantClaims?.Any() == true)
        {
            foreach (var claim in model.TenantClaims)
            {
                claim.UserId = model.Id;
            }
        }
    }
    public async Task UpdateUser(FleetUserModel model, FleetUser item)
    {
        var entry = dbContext.Entry(item);
        if (entry.State == EntityState.Detached)
        {
            entry.State = EntityState.Modified;
        }
        // a new password goes through Identity: its validators run and the security stamp changes; both calls save the whole user
        var result = string.IsNullOrWhiteSpace(model.NewPassword)
            ? await userManager.UpdateAsync(item)
            : await userManager.ResetPasswordAsync(item, await userManager.GeneratePasswordResetTokenAsync(item), model.NewPassword);
        ThrowIfRefused(result, model);
    }
    // what Identity refuses (a taken name or e-mail, a weak password) answers 400 on the field it is about
    static void ThrowIfRefused(IdentityResult result, FleetUserModel model)
    {
        if (result.Succeeded)
        {
            return;
        }

        throw new EntityInputException<FleetUserModel>("Invalid user")
        {
            Item = model,
            InputErrors = result.Errors
                .GroupBy(e => e.Code switch
                {
                    _ when e.Code.StartsWith("Password") => nameof(model.NewPassword),
                    _ when e.Code.EndsWith("Email") => nameof(model.Email),
                    _ when e.Code.EndsWith("UserName") => nameof(model.UserName),
                    _ => e.Code
                })
                .ToDictionary(g => g.Key, g => string.Join(" ", g.Select(e => e.Description)))
        };
    }
    public Task Modify(FleetUserModel item, FleetUser original)
    {
        if (item.UserClaims != null)
        {
            var originalClaims = original.UserClaims!;
            var claimsToRemove = originalClaims
                .Where(oc => item.UserClaims.All(c => c.Id != oc.Id))
                .ToArray();
            var claimsToAdd = item.UserClaims
                .Where(c => originalClaims.All(oc => c.Id != oc.Id))
                .ToArray();
            var claimsToUpdate = originalClaims.Except(claimsToRemove)
                .ToArray();

            if (claimsToRemove.Any())
            {
                dbContext.UserClaims.RemoveRange(claimsToRemove);
            }
            if (claimsToAdd.Any())
            {
                dbContext.UserClaims.AddRange(claimsToAdd);
            }
            if (claimsToUpdate.Any())
            {
                foreach (var claim in claimsToUpdate)
                {
                    var itemClaim = item.UserClaims.First(c => c.Id == claim.Id);
                    if (itemClaim.ClaimValue != claim.ClaimValue)
                    {
                        claim.ClaimValue = itemClaim.ClaimValue;
                        dbContext.Entry(claim).State = EntityState.Modified;
                    }
                }
            }
        }

        var originalModel = mapper.Map<FleetUserModel>(original);
        dbContext.UpdateEntityChildCollection<FleetUserModel, TenantUserClaim, int>(originalModel, item, model => model.TenantClaims, (model, collection) => model.TenantClaims = collection);
        return Task.CompletedTask;
    }


    public Task<int> SaveChanges(CancellationToken token = default)
        => dbContext.SaveChangesAsync(token);


    protected FleetUserSearchObject? Convert(object? so)
        => SearchObjectCoercion.Coerce<FleetUserSearchObject>(so);
}
