/* Copyright (c) 2026 David-irusta
    This code is licensed under the MIT License (see LICENSE file for details) */

using Datagaucha.API.Utils;
using Datagaucha.DAL.interfaces;
using Datagaucha.Domain.Auth;
using Datagaucha.Domain.Exceptions;
using Datagaucha.Domain.Post;
using Datagaucha.Domain.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Net;

namespace Datagaucha.API.Controllers;

[ApiController]
[Route("api/ban")]
public class BanController(IUnitOfWork unitOfWork) : ControllerBase
{
    private readonly IUnitOfWork dataBase = unitOfWork;

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateBanRequest request)
    {
        validationReason(request.reason);
        validationDates(request.bannedAt, request.expiresAt);
        User bannedUser = await getUser(request.userId);

        Ban? existedBan = await this.dataBase.BanRepository.GetBanByUserId(bannedUser.Id);

        if (existedBan != null)
        {
            throw new BusinessConflictException("El usuario ya esta baneado");
        }

        Ban ban = new Ban
        {
            User = bannedUser,
            Person = bannedUser,
            Reason = request.reason.Trim(),
            BannedAt = request.bannedAt,
            ExpiresAt = request.expiresAt
        };

        using var transaction = await this.dataBase.BeginTransactionAsync();

        try
        {
            // 1) Borrar posts PRIMERO
            List<Post> posts = await this.dataBase.PostRepository.GetPostsByUserId(bannedUser.Id);
            foreach (Post post in posts)
            {
                await this.dataBase.PostRepository.Delete(post);
            }
            await this.dataBase.SaveChangesAsync();

            // 2) Recién después crear el ban
            await this.dataBase.BanRepository.Create(ban);
            await this.dataBase.SaveChangesAsync();

            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }

        return Ok(new ResponseDTO<BanDTO>
        {
            code = (int)HttpStatusCode.OK,
            message = "Usuario baneado correctamente y sus publicaciones fueron eliminadas",
            success = true,
            payload = buildDTO(ban)
        });
    }

    [HttpGet]
    public async Task<IActionResult> GetBans([FromQuery] PagedRequest request)
    {
        validationPaged(request.currentPage, request.pageSize);

        List<Ban> bans = await this.dataBase.BanRepository.GetBans(request.currentPage, request.pageSize);

        int totalCount = await this.dataBase.BanRepository.GetTotalBans();

        int totalPages = (int)Math.Ceiling(
            (double)totalCount / request.pageSize
        );

        List<BanDTO> banDTOs = new List<BanDTO>();
        foreach (Ban ban in bans)
        {
            banDTOs.Add(buildDTO(ban));
        }

        return Ok(new PagedResponseDTO<List<BanDTO>>
        {
            code = (int)HttpStatusCode.OK,
            message = "Baneos obtenidos correctamente",
            success = true,
            currentPage = request.currentPage,
            pageSize = request.pageSize,
            totalCount = totalCount,
            totalPages = totalPages,
            payload = banDTOs
        });
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> Update(
        long id,
        [FromBody] UpdateBanRequest request)
    {
        validationReason(request.reason);
        validationDates(request.bannedAt, request.expiresAt);
        Ban? ban = await this.dataBase.BanRepository.GetBanById(id);

        if (ban is null)
        {
            throw new BusinessNotFoundException("El baneo no existe");
        }

        ban.Reason = request.reason.Trim();
        ban.BannedAt = request.bannedAt;
        ban.ExpiresAt = request.expiresAt;

        await this.dataBase.BanRepository.Update(ban);
        await this.dataBase.SaveChangesAsync();

        return Ok(new ResponseDTO<BanDTO>
        {
            code = (int)HttpStatusCode.OK,
            message = "Baneo editado correctamente",
            success = true,
            payload = buildDTO(ban)
        });
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(long id)
    {
        Ban? ban = await this.dataBase.BanRepository.GetBanById(id);

        if (ban is null)
        {
            throw new BusinessNotFoundException("El baneo no existe");
        }

        await this.dataBase.BanRepository.Delete(ban);
        await this.dataBase.SaveChangesAsync();

        return Ok(new ResponseDTO<BanDTO>
        {
            code = (int)HttpStatusCode.OK,
            message = "Baneo eliminado correctamente",
            success = true,
            payload = null
        });
    }

    private static void validationDates(DateTime bannedAt, DateTime? expiresAt)
    {
        if (expiresAt.HasValue && expiresAt.Value <= bannedAt)
        {
            throw new ValidationException(
            "La fecha de finalización debe ser posterior a la fecha de inicio"
            );
        }
    }

    private static void validationReason(string reason)
    {
        if (String.IsNullOrWhiteSpace(reason))
        {
            throw new ValidationException("El motivo del baneo es un dato obligatorio");
        }
    }

    private static void validationPaged(int currentPage, int pageSize)
    {
        if (currentPage < 1)
        {
            throw new ValidationException("La pagina debe ser mayor o igual a 1");
        }

        if (pageSize < 1)
        {
            throw new ValidationException("El tamaño de pagina debe ser mayor o igual a 1");
        }
    }

    private async Task<User> getUser(long userId)
    {
        User? user = await this.dataBase.UserRepository.GetuserById(userId);

        if (user is null)
        {
            throw new BusinessNotFoundException("El usuario no existe");
        }

        return user;
    }

    private static BanDTO buildDTO(Ban ban)
    {
        return new BanDTO
        {
            id = ban.Id,
            userId = ban.User is null ? 0 : ban.User.Id,
            userName = ban.GetUserName(),
            reason = ban.Reason,
            bannedAt = ban.BannedAt,
            expiresAt = ban.ExpiresAt
        };
    }
}